// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using Roxy.Entities.Diagnostics;
using Roxy.Entities.Storage;
using Roxy.Entities.Tests.Fixtures;

namespace Roxy.Entities.Tests.Storage;

public sealed class EntityLifecycleTests {
  [Fact]
  public void Entity_cannot_be_reused_or_cross_world_by_accident() {
    var runtime = new RuntimeBuilder().Build();
    using var firstWorld = runtime.CreateWorld();
    using var secondWorld = runtime.CreateWorld();
    var first = firstWorld.Create();
    Assert.True(firstWorld.Exists(first));
    Assert.False(secondWorld.Exists(first));
    Assert.Throws<ArgumentException>(() => secondWorld.Destroy(first));
    firstWorld.Destroy(first);
    var reused = firstWorld.Create();
    Assert.Equal(first.Index, reused.Index);
    Assert.NotEqual(first.Generation, reused.Generation);
    Assert.False(firstWorld.Exists(first));
    Assert.Throws<InvalidOperationException>(() => firstWorld.Destroy(first));
    firstWorld.ValidateInvariants();
  }

  [Fact]
  public void Dense_rows_cross_chunk_and_page_boundaries_and_release_every_payload() {
    var allocator = new TrackingNativeAllocator();
    using var world = new RuntimeBuilder().Build().CreateWorld(allocator);
    var entities = CreateEntities(world, 4097);
    Assert.Equal(2, world.GetStatistics().EntityPages);
    Assert.Equal(5, world.GetStatistics().ChunkCount);
    Assert.Equal(5, allocator.ActiveBlocks);
    world.ValidateInvariants();

    AssertSwapBack(world, entities[0], entities[1023]);
    AssertSwapBack(world, entities[2049], entities[3071]);
    world.Destroy(entities[^1]);
    Assert.False(world.Exists(entities[^1]));
    Assert.Equal(4, allocator.ActiveBlocks);
    world.ValidateInvariants();

    foreach (var entity in entities) {
      if (!world.Exists(entity)) {
        continue;
      }

      world.Destroy(entity);
      Assert.False(world.Exists(entity));
      world.ValidateInvariants();
    }

    Assert.Equal(0u, world.EntityCount);
    Assert.Equal(0, allocator.ActiveBlocks);
    Assert.Equal(allocator.AllocateCalls, allocator.FreeCalls);
    Assert.Equal(0, world.GetStatistics().ChunkCount);
    Assert.Equal(0, world.GetStatistics().ActivePayloadBytes);
    Assert.Equal(0, world.GetStatistics().RetainedPayloadBytes);
  }

  [Fact]
  public void Separate_runtimes_reuse_local_indices_but_never_world_identity() {
    using var first = new RuntimeBuilder().Build().CreateWorld();
    using var second = new RuntimeBuilder().Build().CreateWorld();
    var firstEntity = first.Create();
    var secondEntity = second.Create();
    Assert.Equal(firstEntity.Index, secondEntity.Index);
    Assert.Equal(firstEntity.Generation, secondEntity.Generation);
    Assert.NotEqual(firstEntity.WorldId, secondEntity.WorldId);
    Assert.False(first.Exists(secondEntity));
    Assert.False(second.Exists(firstEntity));
    Assert.Throws<ArgumentException>(() => first.Destroy(secondEntity));
    Assert.Throws<ArgumentException>(() => second.RequireLocation(firstEntity));
    Assert.True(first.Exists(firstEntity));
    Assert.True(second.Exists(secondEntity));
    first.ValidateInvariants();
    second.ValidateInvariants();
  }

  [Fact]
  public void Invalid_handles_are_rejected_in_identity_order_without_mutating_storage() {
    using var world = new RuntimeBuilder().Build().CreateWorld();
    using var foreign = new RuntimeBuilder().Build().CreateWorld();
    var entity = world.Create();
    var before = world.GetStatistics();
    Entity[] invalid = [
      default, new(0, entity.Index, 1), new(world.Id, entity.Index, 0),
      new(foreign.Id, uint.MaxValue, 0), new(world.Id, uint.MaxValue, 1),
      new(world.Id, entity.Index, entity.Generation + 1)
    ];
    foreach (var handle in invalid) {
      Assert.False(world.Exists(handle));
      Assert.Throws<InvalidOperationException>(() => world.Destroy(handle));
      Assert.Throws<InvalidOperationException>(() => world.RequireLocation(handle));
      Assert.Equal(before, world.GetStatistics());
    }

    var wrongOwner = new Entity(foreign.Id, uint.MaxValue, 1);
    Assert.False(world.Exists(wrongOwner));
    Assert.Throws<ArgumentException>(() => world.Destroy(wrongOwner));
    Assert.Throws<ArgumentException>(() => world.RequireLocation(wrongOwner));
    Assert.Equal(before, world.GetStatistics());
    world.ValidateInvariants();
    world.Destroy(entity);
    Assert.False(world.Exists(entity));
    Assert.Throws<InvalidOperationException>(() => world.RequireLocation(entity));
    Assert.Throws<InvalidOperationException>(() => world.Destroy(entity));
    world.Create();
    world.ValidateInvariants();
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void Read_and_write_access_block_structural_changes_without_side_effects(bool write) {
    using var world = new RuntimeBuilder().Build().CreateWorld();
    var entity = world.Create();
    var before = world.GetStatistics();
    if (write) {
      using var scope = world.Write();
      AssertStructuralBlocked(world, entity, before);
    }
    else {
      using var scope = world.Read();
      AssertStructuralBlocked(world, entity, before);
    }

    world.Destroy(entity);
    Assert.True(world.Exists(world.Create()));
    world.ValidateInvariants();
  }

  [Fact]
  [SuppressMessage("ReSharper", "AccessToDisposedClosure",
    Justification = "Assert.Throws invokes the action synchronously while the outer World is still alive.")]
  public void Scope_exception_releases_access_for_structural_operations() {
    using var world = new RuntimeBuilder().Build().CreateWorld();
    Assert.Throws<InvalidOperationException>((Action)(() =>
    {
      using var scope = world.Write();
      world.Create();
    }));
    var entity = world.Create();
    world.Destroy(entity);
    world.ValidateInvariants();
  }

  [Fact]
  [SuppressMessage("ReSharper", "DisposeOnUsingVariable",
    Justification =
      "Early disposal tests native release and post-disposal guards; using protects cleanup if setup fails.")]
  public void Disposed_world_rejects_lifecycle_and_diagnostics_before_handle_validation() {
    var allocator = new TrackingNativeAllocator();
    using var world = new RuntimeBuilder().Build().CreateWorld(allocator);
    var entity = world.Create();
    Assert.Equal(1, allocator.ActiveBlocks);
    world.Dispose();
    Assert.Equal(0, allocator.ActiveBlocks);
    Assert.Equal(allocator.AllocateCalls, allocator.FreeCalls);
    Assert.Throws<ObjectDisposedException>(() => world.Create());
    Assert.Throws<ObjectDisposedException>(() => world.Exists(entity));
    Assert.Throws<ObjectDisposedException>(() => world.Exists(default));
    Assert.Throws<ObjectDisposedException>(() => world.Destroy(default));
    Assert.Throws<ObjectDisposedException>(() => world.RequireLocation(default));
    Assert.Throws<ObjectDisposedException>(world.ValidateInvariants);
  }

  [Theory]
  [InlineData((int)PreparationStage.EntityPage, 0)]
  [InlineData((int)PreparationStage.EntityPage, 4096)]
  [InlineData((int)PreparationStage.ChunkMetadata, 1024)]
  [InlineData((int)PreparationStage.NativePayload, 0)]
  [InlineData((int)PreparationStage.NativePayload, 1024)]
  [InlineData((int)PreparationStage.AfterNativePayload, 0)]
  [InlineData((int)PreparationStage.AfterNativePayload, 1024)]
  [InlineData((int)PreparationStage.TargetAppend, 1)]
  [InlineData((int)PreparationStage.TargetAppend, 1024)]
  [SuppressMessage("ReSharper", "DisposeOnUsingVariable",
    Justification =
      "Release counters are asserted after explicit disposal; using prevents leaks on earlier assertion failure.")]
  public void Create_preparation_failure_preserves_entities_and_is_retryable(int stageValue, int count) {
    var stage = (PreparationStage)stageValue;
    var allocator = new TrackingNativeAllocator();
    var faults = new PreparationFaults();
    using var world = new RuntimeBuilder().Build().CreateWorld(allocator, faults);
    var entities = CreateEntities(world, count);
    var locations = entities.Select(world.RequireLocation).ToArray();
    var before = world.GetStatistics();
    var blocks = allocator.ActiveBlocks;
    faults.Arm(stage);
    Assert.Throws<OutOfMemoryException>(() => world.Create());
    AssertPreserved(world, entities, locations, before);
    Assert.Equal(blocks, allocator.ActiveBlocks);
    Assert.Equal(allocator.AllocateCalls - allocator.FreeCalls, allocator.ActiveBlocks);
    if (stage == PreparationStage.AfterNativePayload) {
      Assert.Equal(before.GrowthEvents + 1, world.GetStatistics().GrowthEvents);
      Assert.Equal(before.ActivePayloadBytes + ChunkLayout.PAYLOAD_BYTES, world.GetStatistics().PeakPayloadBytes);
    }

    var retried = world.Create();
    Assert.Equal((uint)count, retried.Index);
    Assert.Equal(stage == PreparationStage.EntityPage ? 1u : 2u, retried.Generation);
    Assert.True(world.Exists(retried));
    world.ValidateInvariants();
    world.Dispose();
    Assert.Equal(0, allocator.ActiveBlocks);
    Assert.Equal(allocator.AllocateCalls, allocator.FreeCalls);
  }

  [Theory]
  [InlineData(1, 0)]
  [InlineData(3, 1)]
  [InlineData(1024, 0)]
  [InlineData(1024, 1023)]
  public void Destroy_preparation_failure_preserves_location_and_releases_exclusivity(int count, int row) {
    var allocator = new TrackingNativeAllocator();
    var faults = new PreparationFaults();
    using var world = new RuntimeBuilder().Build().CreateWorld(allocator, faults);
    var entities = CreateEntities(world, count);
    var locations = entities.Select(world.RequireLocation).ToArray();
    var before = world.GetStatistics();
    faults.Arm(PreparationStage.SourceRemoval);
    Assert.Throws<OutOfMemoryException>(() => world.Destroy(entities[row]));
    Assert.Equal(before, world.GetStatistics());
    AssertPreserved(world, entities, locations, before);
    Assert.Equal(before.ChunkCount, allocator.ActiveBlocks);
    using (var _ = world.Read()) { }

    world.Destroy(entities[row]);
    Assert.False(world.Exists(entities[row]));
    Assert.Equal((uint)count - 1, world.EntityCount);
    world.ValidateInvariants();
  }

  [Theory]
  [InlineData(0)]
  [InlineData(1024)]
  [SuppressMessage("ReSharper", "DisposeOnUsingVariable",
    Justification =
      "Release counters are asserted after explicit disposal; using prevents leaks on earlier assertion failure.")]
  public void Native_allocator_zero_return_is_retryable_without_a_leaked_reservation(int count) {
    var allocator = new TrackingNativeAllocator();
    using var world = new RuntimeBuilder().Build().CreateWorld(allocator);
    var entities = CreateEntities(world, count);
    var locations = entities.Select(world.RequireLocation).ToArray();
    var before = world.GetStatistics();
    allocator.FailNextAllocation();
    Assert.Throws<OutOfMemoryException>(() => world.Create());
    AssertPreserved(world, entities, locations, before);
    Assert.Equal(before.ChunkCount, allocator.ActiveBlocks);
    Assert.Equal(before.GrowthEvents, world.GetStatistics().GrowthEvents);
    var entity = world.Create();
    Assert.Equal((uint)count, entity.Index);
    Assert.Equal(2u, entity.Generation);
    world.ValidateInvariants();
    world.Dispose();
    Assert.Equal(0, allocator.ActiveBlocks);
    Assert.Equal(allocator.AllocateCalls - 1, allocator.FreeCalls);
  }

  [Fact]
  public void Warm_create_destroy_with_spare_capacity_does_not_allocate() {
    var allocator = new TrackingNativeAllocator();
    using var world = new RuntimeBuilder().Build().CreateWorld(allocator);
    var anchor = world.Create();
    world.Destroy(world.Create());
    var before = GC.GetAllocatedBytesForCurrentThread();
    for (var index = 0; index < 100; index++) world.Destroy(world.Create());

    var after = GC.GetAllocatedBytesForCurrentThread();
    Assert.Equal(before, after);
    Assert.Equal(1, allocator.AllocateCalls);
    Assert.True(world.Exists(anchor));
    world.ValidateInvariants();
  }

  [Fact]
  public void Active_chunks_are_read_only_diagnostic_snapshots_not_mutable_store_lists() {
    var runtime = new RuntimeBuilder().Build();
    var archetype = new ArchetypeRegistry(runtime.Components).GetOrCreate([]);
    using var store = new ChunkStore(new TrackingNativeAllocator(), new PreparationFaults());
    var empty = store.ActiveChunks;
    using var append = store.PrepareAppend(archetype);
    append.Publish(new Entity(1, 0, 1));
    var active = store.ActiveChunks;
    Assert.Empty(empty);
    Assert.Same(append.Chunk, Assert.Single(active));
    var collection = Assert.IsType<ICollection<ChunkDescriptor>>(active, false);
    Assert.True(collection.IsReadOnly);
    Assert.Throws<NotSupportedException>(collection.Clear);
    store.PrepareRemoval(append.Chunk);
    append.Chunk.RemoveAt(0);
    store.PublishRemoval(append.Chunk);
    Assert.Empty(store.ActiveChunks);
    Assert.Single(active);
  }

  private static Entity[] CreateEntities(World world, int count) {
    var entities = new Entity[count];
    for (var index = 0; index < count; index++) entities[index] = world.Create();

    return entities;
  }

  private static void AssertSwapBack(World world, Entity removed, Entity moved) {
    var location = world.RequireLocation(removed);
    world.Destroy(removed);
    Assert.False(world.Exists(removed));
    Assert.True(world.Exists(moved));
    Assert.Equal(location, world.RequireLocation(moved));
    world.ValidateInvariants();
  }

  private static void AssertStructuralBlocked(World world, Entity entity, WorldStatistics before) {
    var location = world.RequireLocation(entity);
    Assert.Throws<InvalidOperationException>(() => world.Create());
    Assert.Throws<InvalidOperationException>(() => world.Destroy(entity));
    Assert.Equal(before, world.GetStatistics());
    Assert.True(world.Exists(entity));
    Assert.Equal(location, world.RequireLocation(entity));
    world.ValidateInvariants();
  }

  private static void AssertPreserved(World world, Entity[] entities, EntityLocation[] locations,
    WorldStatistics before) {
    var after = world.GetStatistics();
    Assert.Equal(before.EntityCount, after.EntityCount);
    Assert.Equal(before.ArchetypeCount, after.ArchetypeCount);
    Assert.Equal(before.ChunkCount, after.ChunkCount);
    Assert.Equal(before.ActivePayloadBytes, after.ActivePayloadBytes);
    Assert.Equal(0, after.RetainedPayloadBytes);
    for (var index = 0; index < entities.Length; index++) {
      Assert.True(world.Exists(entities[index]));
      Assert.Equal(locations[index], world.RequireLocation(entities[index]));
    }

    world.ValidateInvariants();
  }
}

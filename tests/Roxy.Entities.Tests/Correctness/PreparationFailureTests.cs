// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Roxy.Entities.Diagnostics;
using Roxy.Entities.Storage;
using Roxy.Entities.Tests.Fixtures;

namespace Roxy.Entities.Tests.Correctness;

public sealed class PreparationFailureTests {
  [Fact]
  public void Failed_migration_keeps_entity_values_and_native_ownership() {
    var allocator = new TrackingNativeAllocator();
    var faults = new PreparationFaults();
    try {
      using var world = CreateRuntime().CreateWorld(allocator, faults);
      var entity = world.Create();
      var position = new Position { Value = new Vector3(7, 8, 9) };
      world.Add(entity, in position);
      var blocksBefore = allocator.ActiveBlocks;
      faults.Arm(PreparationStage.AfterNativePayload);
      Assert.Throws<OutOfMemoryException>(() => world.Add<Velocity>(entity));
      faults.Disarm();

      Assert.Equal(blocksBefore, allocator.ActiveBlocks);
      using (var read = world.Read()) {
        Assert.Equal(position.Value, read.Get<Position>(entity).Value);
        Assert.False(read.Has<Velocity>(entity));
      }

      world.ValidateInvariants();
      world.Add<Velocity>(entity);
      world.ValidateInvariants();
    }
    finally {
      Assert.Equal(0, allocator.ActiveBlocks);
      Assert.Equal(allocator.AllocateCalls, allocator.FreeCalls);
    }
  }

  [Theory]
  [InlineData((int)PreparationStage.Archetype, false)]
  [InlineData((int)PreparationStage.Transition, false)]
  [InlineData((int)PreparationStage.ChunkMetadata, false)]
  [InlineData((int)PreparationStage.NativePayload, false)]
  [InlineData((int)PreparationStage.AfterNativePayload, false)]
  [InlineData((int)PreparationStage.TargetAppend, false)]
  [InlineData((int)PreparationStage.Archetype, true)]
  [InlineData((int)PreparationStage.Transition, true)]
  [InlineData((int)PreparationStage.ChunkMetadata, true)]
  [InlineData((int)PreparationStage.NativePayload, true)]
  [InlineData((int)PreparationStage.AfterNativePayload, true)]
  [InlineData((int)PreparationStage.TargetAppend, true)]
  public void Failed_add_or_remove_preserves_all_live_rows_and_allows_retry(int stageValue, bool remove) {
    var allocator = new TrackingNativeAllocator();
    var faults = new PreparationFaults();
    try {
      using var world = CreateRuntime().CreateWorld(allocator, faults);
      var sentinel = world.Create();
      world.Add(sentinel, new Health(73));
      var entity = world.Create();
      world.Add(entity, new Position(new Vector3(7, 8, 9)));
      if (remove) {
        world.Add(entity, new Velocity(new Vector3(10, 11, 12)));
        world.Add<Player>(entity);
      }

      var before = world.GetStatistics();
      var snapshot = Capture(world, [sentinel, entity]);
      faults.Arm((PreparationStage)stageValue);
      Assert.Throws<OutOfMemoryException>(() => Migrate(world, entity, remove));
      faults.Disarm();
      AssertUnchanged(world, allocator, before, snapshot);
      Migrate(world, entity, remove);
      world.ValidateInvariants();
      using var read = world.Read();
      Assert.Equal(new Vector3(7, 8, 9), read.Get<Position>(entity).Value);
      Assert.Equal(!remove, read.Has<Velocity>(entity));
      Assert.Equal(remove, read.Has<Player>(entity));
      Assert.Equal(73, read.Get<Health>(sentinel).Value);
      if (!remove) {
        Assert.Equal(new Vector3(10, 11, 12), read.Get<Velocity>(entity).Value);
      }
    }
    finally {
      AssertReleased(allocator);
    }
  }

  [Theory]
  [InlineData((int)PreparationStage.ChunkMetadata)]
  [InlineData((int)PreparationStage.NativePayload)]
  [InlineData((int)PreparationStage.AfterNativePayload)]
  [InlineData((int)PreparationStage.TargetAppend)]
  public void Failed_create_does_not_publish_a_reserved_entity(int stageValue) {
    var allocator = new TrackingNativeAllocator();
    var faults = new PreparationFaults();
    try {
      using var world = CreateRuntime().CreateWorld(allocator, faults);
      var sentinel = world.Create();
      world.Add(sentinel, new Health(91));
      var before = world.GetStatistics();
      var snapshot = Capture(world, [sentinel]);
      faults.Arm((PreparationStage)stageValue);
      Assert.Throws<OutOfMemoryException>(() => world.Create());
      faults.Disarm();
      AssertUnchanged(world, allocator, before, snapshot);
      var created = world.Create();
      Assert.True(world.Exists(created));
      Assert.Equal(2u, world.EntityCount);
      using (var read = world.Read()) {
        Assert.False(read.Has<Position>(created));
        Assert.False(read.Has<Velocity>(created));
        Assert.False(read.Has<Health>(created));
        Assert.False(read.Has<Player>(created));
        Assert.Equal(91, read.Get<Health>(sentinel).Value);
      }

      world.ValidateInvariants();
    }
    finally {
      AssertReleased(allocator);
    }
  }

  [Theory]
  [InlineData(0)]
  [InlineData(4096)]
  public void Entity_page_failure_only_occurs_at_a_growth_boundary(int initialCount) {
    var allocator = new TrackingNativeAllocator();
    var faults = new PreparationFaults();
    try {
      using var world = CreateRuntime().CreateWorld(allocator, faults);
      var entities = new List<Entity>();
      for (var index = 0; index < initialCount; index++) entities.Add(world.Create());
      var before = world.GetStatistics();
      var snapshot = Capture(world, entities);
      faults.Arm(PreparationStage.EntityPage);
      Assert.Throws<OutOfMemoryException>(() => world.Create());
      faults.Disarm();
      AssertUnchanged(world, allocator, before, snapshot);
      Assert.Equal(before.EntityPages, world.GetStatistics().EntityPages);
      Assert.Equal(before.AllocatedSlots, world.GetStatistics().AllocatedSlots);
      var created = world.Create();
      Assert.True(world.Exists(created));
      Assert.Equal(before.EntityCount + 1, world.EntityCount);
      Assert.Equal(before.EntityPages + 1, world.GetStatistics().EntityPages);
      AssertRows(world, snapshot, true);
      world.ValidateInvariants();
    }
    finally {
      AssertReleased(allocator);
    }
  }

  [Theory]
  [InlineData(0)]
  [InlineData(1)]
  [InlineData(2)]
  public void Source_removal_failure_from_full_chunk_precedes_all_row_changes(int operation) {
    var allocator = new TrackingNativeAllocator();
    var faults = new PreparationFaults();
    try {
      var runtime = CreateRuntime();
      using var world = runtime.CreateWorld(allocator, faults);
      var capacity = ChunkLayout.Create([
        runtime.Components.Resolve<Position>(), runtime.Components.Resolve<Velocity>(),
        runtime.Components.Resolve<Health>()
      ]).Capacity;
      var entities = new Entity[capacity];
      for (var index = 0; index < capacity; index++) {
        var entity = world.Create();
        world.Add(entity, new Position(new Vector3(index, index + 1, index + 2)));
        world.Add(entity, new Velocity(new Vector3(-index, 5, 6)));
        world.Add(entity, new Health(index + 100));
        entities[index] = entity;
      }

      Assert.Equal(1, world.GetStatistics().ChunkCount);
      Assert.Equal(world.RequireLocation(entities[0]).ChunkId, world.RequireLocation(entities[^1]).ChunkId);
      Assert.Equal((uint)(capacity - 1), world.RequireLocation(entities[^1]).Row);
      var target = entities[capacity / 2];
      var snapshot = Capture(world, entities);
      var before = world.GetStatistics();
      faults.Arm(PreparationStage.SourceRemoval);
      Assert.Throws<OutOfMemoryException>(() => RemoveFromSource(world, target, operation));
      faults.Disarm();
      AssertUnchanged(world, allocator, before, snapshot);
      RemoveFromSource(world, target, operation);
      AssertRows(world, snapshot.Where(pair => pair.Key != target).ToDictionary(), false);
      Assert.Equal(operation != 2, world.Exists(target));
      Assert.Equal(before.EntityCount - (operation == 2 ? 1u : 0u), world.EntityCount);
      if (operation != 2) {
        using var read = world.Read();
        Assert.Equal(snapshot[target].Position, read.Get<Position>(target).Value);
        Assert.Equal(snapshot[target].Health, read.Get<Health>(target).Value);
        Assert.Equal(operation == 0, read.Has<Velocity>(target));
        Assert.Equal(operation == 0, read.Has<Player>(target));
      }

      world.ValidateInvariants();
    }
    finally {
      AssertReleased(allocator);
    }
  }

  [Fact]
  public void Second_payload_occurrence_releases_only_the_aborted_owner() {
    var allocator = new TrackingNativeAllocator();
    var faults = new PreparationFaults();
    try {
      using var world = CreateRuntime().CreateWorld(allocator, faults);
      var entity = world.Create();
      faults.Arm(PreparationStage.AfterNativePayload, 2);
      world.Add(entity, new Position(new Vector3(7, 8, 9)));
      var snapshot = Capture(world, [entity]);
      var before = world.GetStatistics();
      Assert.Throws<OutOfMemoryException>(() => world.Add<Velocity>(entity));
      faults.Disarm();
      AssertUnchanged(world, allocator, before, snapshot);
      Assert.Equal(before.GrowthEvents + 1, world.GetStatistics().GrowthEvents);
      world.Add<Velocity>(entity);
      world.ValidateInvariants();
    }
    finally {
      AssertReleased(allocator);
    }
  }

  [Fact]
  public void Statistics_count_actual_pages_payloads_and_explicit_payload_growth() {
    var allocator = new TrackingNativeAllocator();
    try {
      using var world = CreateRuntime().CreateWorld(allocator);
      Assert.Equal(new WorldStatistics(0, 0, 0, 1, 0, 0, 0, 0, 0), world.GetStatistics());
      var entities = new List<Entity>();
      for (var index = 1; index <= 4097; index++) {
        entities.Add(world.Create());
        var chunks = (index + 1023) / 1024;
        Assert.Equal(new WorldStatistics((uint)index, (uint)index, (index + 4095) / 4096, 1, chunks,
          chunks * 16384L, 0, chunks * 16384L, chunks), world.GetStatistics());
        Assert.Equal(chunks, allocator.ActiveBlocks);
        Assert.Equal(chunks, allocator.AllocateCalls);
      }

      foreach (var entity in entities) world.Destroy(entity);
      Assert.Equal(new WorldStatistics(0, 4097, 2, 1, 0, 0, 0, 5 * 16384L, 5), world.GetStatistics());
      Assert.Equal(0, allocator.ActiveBlocks);
      world.ValidateInvariants();
    }
    finally {
      AssertReleased(allocator);
    }
  }

  private static void Migrate(World world, Entity entity, bool remove) {
    if (remove) {
      world.Remove<Velocity>(entity);
    }
    else {
      world.Add(entity, new Velocity(new Vector3(10, 11, 12)));
    }
  }

  private static void RemoveFromSource(World world, Entity entity, int operation) {
    switch (operation) {
      case 0: world.Add<Player>(entity); break;
      case 1: world.Remove<Velocity>(entity); break;
      case 2: world.Destroy(entity); break;
      default: throw new ArgumentOutOfRangeException(nameof(operation));
    }
  }

  private static Dictionary<Entity, Snapshot> Capture(World world, IEnumerable<Entity> entities) {
    var snapshot = new Dictionary<Entity, Snapshot>();
    using var read = world.Read();
    foreach (var entity in entities) {
      var position = read.Has<Position>(entity);
      var velocity = read.Has<Velocity>(entity);
      var health = read.Has<Health>(entity);
      snapshot.Add(entity, new Snapshot(world.RequireLocation(entity), position, velocity, health,
        read.Has<Player>(entity), position ? read.Get<Position>(entity).Value : default,
        velocity ? read.Get<Velocity>(entity).Value : default, health ? read.Get<Health>(entity).Value : 0));
    }

    return snapshot;
  }

  private static void AssertUnchanged(World world, TrackingNativeAllocator allocator, WorldStatistics before,
    Dictionary<Entity, Snapshot> snapshot) {
    Assert.Equal(before.EntityCount, world.EntityCount);
    var after = world.GetStatistics();
    Assert.Equal(before.ChunkCount, after.ChunkCount);
    Assert.Equal(before.ActivePayloadBytes, after.ActivePayloadBytes);
    Assert.Equal(0, after.RetainedPayloadBytes);
    Assert.Equal(before.ChunkCount, allocator.ActiveBlocks);
    Assert.Equal(allocator.ActiveBlocks * 16384L, after.ActivePayloadBytes);
    AssertRows(world, snapshot, true);
    world.ValidateInvariants();
  }

  private static void AssertRows(World world, Dictionary<Entity, Snapshot> expected, bool locations) {
    var actual = Capture(world, expected.Keys);
    foreach (var (entity, row) in expected) {
      Assert.True(world.Exists(entity));
      Assert.Equal(locations ? row : row with { Location = actual[entity].Location }, actual[entity]);
    }
  }

  private static void AssertReleased(TrackingNativeAllocator allocator) {
    Assert.Equal(0, allocator.ActiveBlocks);
    Assert.Equal(allocator.AllocateCalls, allocator.FreeCalls);
  }

  [SuppressMessage("ReSharper", "NotAccessedPositionalProperty.Local",
    Justification =
      "Every snapshot property participates in record equality, which checks presence and values after failures.")]
  private sealed record Snapshot(
    EntityLocation Location,
    bool HasPosition,
    bool HasVelocity,
    bool HasHealth,
    bool HasPlayer,
    Vector3 Position,
    Vector3 Velocity,
    int Health);
}

// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Roxy.Entities.Diagnostics;
using Roxy.Entities.Tests.Fixtures;
using static Roxy.Entities.Tests.Fixtures.CleanupComponents;
using static Roxy.Entities.Tests.Fixtures.TestBuffers;

namespace Roxy.Entities.Tests.Cleanup;

[SuppressMessage("ReSharper", "AccessToDisposedClosure",
  Justification = "Every delegate runs before the method that creates it returns and disposes what it captures.")]
public sealed class CleanupStructureTests {
  [Fact]
  public void Destroying_keeps_only_the_cleanup_components() {
    using var world = CreateCleanupRuntime().CreateWorld();
    var entity = world.Create();
    world.Add(entity, new Position(new Vector3(1)));
    world.Add(entity, new Body(7));
    world.Add<Player>(entity);
    world.Add(entity, new Sound(9));
    world.Add<Tracked>(entity);

    world.Destroy(entity);

    Assert.False(world.Exists(entity));
    Assert.True(world.IsAwaitingCleanup(entity));
    using (var read = world.Read()) {
      Assert.Equal(new Body(7), read.Get<Body>(entity));
      Assert.Equal(new Sound(9), read.Get<Sound>(entity));
      Assert.True(read.Has<Tracked>(entity));
      Assert.True(read.Has<AwaitingCleanup>(entity));
      Assert.False(read.Has<Position>(entity));
      Assert.False(read.Has<Player>(entity));
    }

    world.ValidateInvariants();
  }

  [Fact]
  public void Removing_the_last_cleanup_component_frees_a_destroyed_entity() {
    using var world = CreateCleanupRuntime().CreateWorld();
    var entity = Create(world, 7);
    world.Add(entity, new Sound(9));
    world.Destroy(entity);

    world.Remove<Body>(entity);
    Assert.True(world.IsAwaitingCleanup(entity));
    using (var read = world.Read()) {
      Assert.False(read.Has<Body>(entity));
      Assert.Equal(new Sound(9), read.Get<Sound>(entity));
    }

    world.Remove<Sound>(entity);
    Assert.False(world.IsAwaitingCleanup(entity));
    Assert.False(world.Exists(entity));
    Assert.Throws<InvalidOperationException>(() => world.Remove<Sound>(entity));
    Assert.Throws<InvalidOperationException>(() => world.Destroy(entity));
    Assert.Equal(0, world.GetStatistics().ChunkCount);
    world.ValidateInvariants();

    var next = world.Create();
    Assert.Equal(entity.Index, next.Index);
    Assert.NotEqual(entity.Generation, next.Generation);
    Assert.False(world.IsAwaitingCleanup(next));
  }

  [Fact]
  public void Removing_the_only_component_of_a_living_entity_does_not_destroy_it() {
    using var world = CreateCleanupRuntime().CreateWorld();
    var entity = Create(world, 7);

    world.Remove<Body>(entity);

    Assert.True(world.Exists(entity));
    Assert.False(world.IsAwaitingCleanup(entity));
    Assert.Equal(1u, world.EntityCount);
    world.Destroy(entity);
    Assert.False(world.IsAwaitingCleanup(entity));
    Assert.Equal(0, world.GetStatistics().ChunkCount);
  }

  [Fact]
  public void Every_way_to_change_a_destroyed_entity_fails_as_if_it_were_dead() {
    using var world = CreateCleanupRuntime().CreateWorld();
    var entity = Create(world, 7);
    world.Destroy(entity);

    Action[] operations = [
      () => world.Destroy(entity), () => world.Add(entity, new Position(default)), () => world.Add<Player>(entity),
      () => world.Add(entity, new Body(8)), () => world.Add<Tracked>(entity), () => world.AddBuffer(entity, Items(1)),
      () => world.AddBuffer(entity, Voices(9)), () => world.Remove<Position>(entity), () => world.Remove<Sound>(entity)
    ];
    foreach (var operation in operations)
      Assert.Equal("Entity is not alive.", Assert.Throws<InvalidOperationException>(operation).Message);

    Assert.True(world.IsAwaitingCleanup(entity));
    using (var read = world.Read()) {
      Assert.Equal(new Body(7), read.Get<Body>(entity));
    }

    world.ValidateInvariants();
  }

  [Fact]
  public void The_application_cannot_add_or_remove_the_tag() {
    using var world = CreateCleanupRuntime().CreateWorld();
    var alive = Create(world, 1);
    var destroyed = Create(world, 2);
    world.Destroy(destroyed);

    foreach (var entity in new[] { alive, destroyed }) {
      Assert.Throws<InvalidOperationException>(() => world.Add<AwaitingCleanup>(entity));
      Assert.Throws<InvalidOperationException>(() => world.Remove<AwaitingCleanup>(entity));
    }

    Assert.Throws<InvalidOperationException>(() => world.Blueprint().Add<AwaitingCleanup>());
    Assert.True(world.Exists(alive));
    Assert.True(world.IsAwaitingCleanup(destroyed));
    world.ValidateInvariants();
  }

  [Fact]
  [SuppressMessage("ReSharper", "DisposeOnUsingVariable",
    Justification = "The test disposes the World to check the guard; using keeps cleanup if an assertion fails.")]
  public void IsAwaitingCleanup_accepts_any_handle() {
    using var world = CreateCleanupRuntime().CreateWorld();
    using var other = CreateCleanupRuntime().CreateWorld();
    var destroyed = Create(world, 1);
    var foreign = Create(other, 1);
    world.Destroy(destroyed);
    other.Destroy(foreign);

    Assert.False(world.IsAwaitingCleanup(default));
    Assert.False(world.IsAwaitingCleanup(foreign));
    Assert.True(other.IsAwaitingCleanup(foreign));
    Assert.False(world.IsAwaitingCleanup(new Entity(world.Id, destroyed.Index, destroyed.Generation + 1)));
    Assert.False(world.IsAwaitingCleanup(new Entity(world.Id, 900, 1)));
    world.Dispose();
    Assert.Throws<ObjectDisposedException>(() => world.IsAwaitingCleanup(destroyed));
  }

  [Theory]
  [InlineData(0)]
  [InlineData(1)]
  [InlineData(2)]
  public void The_other_rows_of_the_chunk_keep_their_values(int destroyed) {
    using var world = CreateCleanupRuntime().CreateWorld();
    Entity[] entities = [Create(world, 0), Create(world, 1), Create(world, 2)];
    foreach (var entity in entities) world.Add(entity, new Health(entity.GetHashCode()));

    world.Destroy(entities[destroyed]);
    world.ValidateInvariants();
    AssertBodies(world, entities);

    world.Destroy(entities[(destroyed + 1) % 3]);
    world.Remove<Body>(entities[destroyed]);
    world.ValidateInvariants();
    using var read = world.Read();
    for (var index = 0; index < entities.Length; index++)
      if (index != destroyed) {
        Assert.Equal(new Body(index), read.Get<Body>(entities[index]));
      }
  }

  [Theory]
  [InlineData(INLINE_VOICES)]
  [InlineData(30)]
  public void Cleanup_buffers_move_with_the_entity_and_the_others_are_freed(int voices) {
    var allocator = new TrackingNativeAllocator();
    using (var world = CreateCleanupRuntime().CreateWorld(allocator)) {
      var entity = world.Create();
      world.AddBuffer(entity, Voices(voices));
      world.AddBuffer(entity, Items(40));
      var neighbor = world.Create();
      world.AddBuffer(neighbor, Voices(50));
      world.AddBuffer(neighbor, Items(60));

      world.Destroy(entity);
      world.ValidateInvariants();
      Assert.Equal(2 + (voices > INLINE_VOICES ? 1 : 0), world.GetStatistics().BufferBlockCount);
      using (var read = world.Read()) {
        Assert.Equal(Voices(voices), read.GetBuffer<Voice>(entity).AsReadOnlySpan());
        Assert.Equal(Voices(50), read.GetBuffer<Voice>(neighbor).AsReadOnlySpan());
        Assert.Equal(Items(60), read.GetBuffer<Item>(neighbor).AsReadOnlySpan());
      }

      world.Remove<Voice>(entity);
      world.ValidateInvariants();
      Assert.Equal(2, world.GetStatistics().BufferBlockCount);
      // Left for the World to free.
      world.Destroy(neighbor);
      Assert.Equal(1, world.GetStatistics().BufferBlockCount);
    }

    Assert.Equal(0, allocator.ActiveBlocks);
    Assert.Equal(allocator.AllocateCalls, allocator.FreeCalls);
  }

  [Theory]
  [InlineData((int)PreparationStage.Archetype)]
  [InlineData((int)PreparationStage.Transition)]
  [InlineData((int)PreparationStage.TargetAppend)]
  [InlineData((int)PreparationStage.ChunkMetadata)]
  [InlineData((int)PreparationStage.NativePayload)]
  [InlineData((int)PreparationStage.AfterNativePayload)]
  [InlineData((int)PreparationStage.SourceRemoval)]
  public void A_failed_destruction_leaves_the_entity_alive(int stage) {
    var allocator = new TrackingNativeAllocator();
    var faults = new PreparationFaults();
    using (var world = CreateCleanupRuntime().CreateWorld(allocator, faults)) {
      var entity = Create(world, 7);
      world.Add(entity, new Health(3));
      world.AddBuffer(entity, Items(40));
      world.AddBuffer(entity, Voices(30));
      var before = world.GetStatistics();

      faults.Arm((PreparationStage)stage);
      Assert.Throws<OutOfMemoryException>(() => world.Destroy(entity));
      faults.Disarm();

      Assert.True(world.Exists(entity));
      Assert.False(world.IsAwaitingCleanup(entity));
      var after = world.GetStatistics();
      Assert.Equal((before.EntityCount, 0u, before.BufferBytes),
        (after.EntityCount, after.AwaitingCleanupCount, after.BufferBytes));
      using (var read = world.Read()) {
        Assert.Equal(new Body(7), read.Get<Body>(entity));
        Assert.Equal(3, read.Get<Health>(entity).Value);
        Assert.Equal(Items(40), read.GetBuffer<Item>(entity).AsReadOnlySpan());
        Assert.Equal(Voices(30), read.GetBuffer<Voice>(entity).AsReadOnlySpan());
      }

      world.ValidateInvariants();
      world.Destroy(entity);
      Assert.True(world.IsAwaitingCleanup(entity));
      world.ValidateInvariants();
    }

    Assert.Equal(0, allocator.ActiveBlocks);
  }

  [Fact]
  public void Freeing_a_destroyed_entity_asks_for_no_memory() {
    var allocator = new TrackingNativeAllocator();
    using var world = CreateCleanupRuntime().CreateWorld(allocator);
    var entity = Create(world, 7);
    world.Destroy(entity);

    allocator.FailNextAllocation();
    world.Remove<Body>(entity);

    Assert.False(world.IsAwaitingCleanup(entity));
    Assert.Equal(0, allocator.ActiveBlocks);
  }

  [Fact]
  public void Living_and_destroyed_entities_are_counted_apart() {
    using var world = CreateCleanupRuntime().CreateWorld();
    Entity[] entities = [.. Enumerable.Range(0, 3000).Select(index => Create(world, index))];
    var plain = world.Create();
    AssertCounts(world, 3001, 0);

    for (var index = 0; index < entities.Length; index += 2) world.Destroy(entities[index]);
    world.Destroy(plain);
    AssertCounts(world, 1500, 1500);
    world.ValidateInvariants();

    for (var index = 0; index < entities.Length; index += 4) world.Remove<Body>(entities[index]);
    AssertCounts(world, 1500, 750);
    world.ValidateInvariants();
  }

  [Fact]
  public void Structural_changes_are_refused_while_an_access_is_active() {
    using var world = CreateCleanupRuntime().CreateWorld();
    var entity = Create(world, 7);
    using (world.Read()) {
      Assert.Throws<InvalidOperationException>(() => world.Destroy(entity));
    }

    Assert.True(world.Exists(entity));
    world.Destroy(entity);
    using (world.Read()) {
      Assert.Throws<InvalidOperationException>(() => world.Remove<Body>(entity));
    }

    Assert.True(world.IsAwaitingCleanup(entity));
  }

  private static Entity Create(World world, int handle) {
    var entity = world.Create();
    world.Add(entity, new Body(handle));
    return entity;
  }

  private static void AssertBodies(World world, Entity[] entities) {
    using var read = world.Read();
    for (var index = 0; index < entities.Length; index++)
      Assert.Equal(new Body(index), read.Get<Body>(entities[index]));
  }

  private static void AssertCounts(World world, uint alive, uint awaiting) {
    Assert.Equal(alive, world.EntityCount);
    Assert.Equal((alive, awaiting), (world.GetStatistics().EntityCount, world.GetStatistics().AwaitingCleanupCount));
  }
}

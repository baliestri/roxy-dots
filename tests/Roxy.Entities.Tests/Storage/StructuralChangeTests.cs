// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Roxy.Entities.Diagnostics;
using Roxy.Entities.Tests.Fixtures;

namespace Roxy.Entities.Tests.Storage;

public sealed class StructuralChangeTests {
  [Fact]
  public void Add_and_remove_preserve_shared_values() {
    using var world = CreateRuntime().CreateWorld();
    var entity = world.Create();
    var position = new Position(new Vector3(1, 2, 3));
    var velocity = new Velocity(new Vector3(4, 5, 6));
    world.Add(entity, in position);
    world.Add(entity, in velocity);
    world.Add<Player>(entity);
    using (var read = world.Read()) {
      Assert.Equal(position.Value, read.Get<Position>(entity).Value);
      Assert.Equal(velocity.Value, read.Get<Velocity>(entity).Value);
      Assert.True(read.Has<Player>(entity));
    }

    world.Remove<Velocity>(entity);
    using (var read = world.Read()) {
      Assert.Equal(position.Value, read.Get<Position>(entity).Value);
      Assert.True(read.Has<Player>(entity));
      Assert.False(read.Has<Velocity>(entity));
    }

    world.Remove<Player>(entity);
    using (var read = world.Read()) {
      Assert.False(read.Has<Player>(entity));
    }

    Assert.Equal(1u, world.EntityCount);
    Assert.True(world.Exists(entity));
    world.ValidateInvariants();
  }

  [Fact]
  public void Strict_failures_do_not_change_values_location_or_payloads() {
    using var world = CreateRuntime().CreateWorld();
    var entity = world.Create();
    world.Add(entity, new Position(new Vector3(7, 8, 9)));
    var location = world.RequireLocation(entity);
    var before = world.GetStatistics();
    Assert.Throws<InvalidOperationException>(() => world.Add<Position>(entity));
    Assert.Throws<InvalidOperationException>(() => world.Add(entity, new Position(new Vector3(99))));
    Assert.Throws<InvalidOperationException>(() => world.Remove<Velocity>(entity));
    Assert.Throws<InvalidOperationException>(() => world.Add<Oversized>(entity));
    Assert.Throws<InvalidOperationException>(() => world.Add(entity, default(Oversized)));
    Assert.Throws<InvalidOperationException>(() => world.Add(entity, default(Player)));
    Assert.Throws<InvalidOperationException>(() => world.Add<Value<int>>(entity));
    Assert.Throws<InvalidOperationException>(() => world.Add(entity, new Value<int>(1)));
    Assert.Throws<InvalidOperationException>(() => world.Remove<Value<int>>(entity));
    Assert.Equal(location, world.RequireLocation(entity));
    Assert.Equal(before, world.GetStatistics());
    using (var read = world.Read()) {
      Assert.Equal(new Vector3(7, 8, 9), read.Get<Position>(entity).Value);
      Assert.False(read.Has<Player>(entity));
    }

    world.ValidateInvariants();
  }

  [Fact]
  public void Default_add_clears_only_its_element_without_running_constructor() {
    using var world = CreateRuntime().CreateWorld();
    var first = world.Create();
    var second = world.Create();
    var third = world.Create();
    world.Add(first, new Constructed());
    world.Add<Constructed>(second);
    world.Add(third, new Constructed());
    world.Remove<Constructed>(third);
    world.Add<Constructed>(third);
    using (var read = world.Read()) {
      Assert.Equal(42, read.Get<Constructed>(first).Value);
      Assert.Equal(0, read.Get<Constructed>(second).Value);
      Assert.Equal(0, read.Get<Constructed>(third).Value);
    }

    world.ValidateInvariants();
  }

  [Fact]
  public void Empty_origin_is_freed_after_destination_is_published() {
    var allocator = new TrackingNativeAllocator();
    using var world = CreateRuntime().CreateWorld(allocator);
    var entity = world.Create();
    world.Add(entity, new Position(new Vector3(13, 14, 15)));
    world.Add<Player>(entity);
    world.Remove<Player>(entity);
    Assert.Equal(1, allocator.ActiveBlocks);
    Assert.Equal(3, allocator.FreeCalls);
    using (var read = world.Read()) {
      Assert.Equal(new Vector3(13, 14, 15), read.Get<Position>(entity).Value);
    }

    world.Remove<Position>(entity);
    Assert.Equal(1, allocator.ActiveBlocks);
    Assert.True(world.Exists(entity));
    Assert.Equal(1u, world.EntityCount);
    world.ValidateInvariants();
    world.Destroy(entity);
    Assert.Equal(0, allocator.ActiveBlocks);
    Assert.Equal(allocator.AllocateCalls, allocator.FreeCalls);
  }

  [Theory]
  [InlineData(0)]
  [InlineData(204)]
  [InlineData(407)]
  public void Full_and_middle_chunk_migrations_repair_swap_back_and_preserve_all_columns(int row) {
    using var world = CreateRuntime().CreateWorld();
    var entities = new Entity[817];
    for (var index = 0; index < entities.Length; index++) {
      var entity = world.Create();
      world.Add(entity, new Position(new Vector3(index, index + 1, index + 2)));
      world.Add(entity, new Velocity(new Vector3(-index, 5, 6)));
      entities[index] = entity;
    }

    var location = world.RequireLocation(entities[row]);
    Assert.Equal(location.ChunkId, world.RequireLocation(entities[407]).ChunkId);
    world.Add<Player>(entities[row]);
    if (row != 407) {
      Assert.Equal(location, world.RequireLocation(entities[407]));
    }

    world.ValidateInvariants();
    world.Remove<Player>(entities[row]);
    world.ValidateInvariants();
    world.Remove<Velocity>(entities[600]);
    world.ValidateInvariants();
    using (var read = world.Read()) {
      for (var index = 0; index < entities.Length; index++) {
        Assert.Equal(new Vector3(index, index + 1, index + 2), read.Get<Position>(entities[index]).Value);
        Assert.False(read.Has<Player>(entities[index]));
        Assert.Equal(index != 600, read.Has<Velocity>(entities[index]));
        if (index != 600) {
          Assert.Equal(new Vector3(-index, 5, 6), read.Get<Velocity>(entities[index]).Value);
        }
      }
    }

    Assert.Equal((uint)entities.Length, world.EntityCount);
    foreach (var entity in entities) world.Destroy(entity);
    Assert.Equal(0, world.GetStatistics().ActivePayloadBytes);
    world.ValidateInvariants();
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void Read_and_write_block_all_migration_overloads(bool write) {
    using var world = CreateRuntime().CreateWorld();
    var entity = world.Create();
    world.Add<Position>(entity);
    var before = world.GetStatistics();
    var location = world.RequireLocation(entity);
    if (write) {
      using var scope = world.Write();
      AssertMigrationsBlocked(world, entity);
    }
    else {
      using var scope = world.Read();
      AssertMigrationsBlocked(world, entity);
    }

    Assert.Equal(before, world.GetStatistics());
    Assert.Equal(location, world.RequireLocation(entity));
    world.Add<Velocity>(entity);
    world.Remove<Position>(entity);
    world.ValidateInvariants();
  }

  [Fact]
  [SuppressMessage("ReSharper", "DisposeOnUsingVariable",
    Justification =
      "The test explicitly disposes the World before validating API error precedence; using protects setup cleanup.")]
  public void Identity_and_world_lifetime_are_validated_before_component_registration() {
    using var world = CreateRuntime().CreateWorld();
    using var other = CreateRuntime().CreateWorld();
    var stale = world.Create();
    world.Destroy(stale);
    var live = world.Create();
    foreach (var entity in new[] { default(Entity), stale, new Entity(world.Id, uint.MaxValue, 1) }) {
      Assert.Throws<InvalidOperationException>(() => world.Add<Position>(entity));
      Assert.Throws<InvalidOperationException>(() => world.Add(entity, default(Position)));
      Assert.Throws<InvalidOperationException>(() => world.Remove<Position>(entity));
    }

    var foreign = other.Create();
    Assert.Throws<ArgumentException>(() => world.Add<Value<int>>(foreign));
    Assert.Throws<ArgumentException>(() => world.Add(foreign, new Value<int>(3)));
    Assert.Throws<ArgumentException>(() => world.Remove<Value<int>>(foreign));
    Assert.True(world.Exists(live));
    world.Dispose();
    Assert.Throws<ObjectDisposedException>(() => world.Add<Value<int>>(default(Entity)));
    Assert.Throws<ObjectDisposedException>(() => world.Add(default(Entity), new Value<int>(3)));
    Assert.Throws<ObjectDisposedException>(() => world.Remove<Value<int>>(default(Entity)));
  }

  [Theory]
  [InlineData((int)PreparationStage.Archetype, false)]
  [InlineData((int)PreparationStage.Transition, false)]
  [InlineData((int)PreparationStage.AfterNativePayload, false)]
  [InlineData((int)PreparationStage.SourceRemoval, false)]
  [InlineData((int)PreparationStage.Archetype, true)]
  [InlineData((int)PreparationStage.Transition, true)]
  [InlineData((int)PreparationStage.AfterNativePayload, true)]
  [InlineData((int)PreparationStage.SourceRemoval, true)]
  [SuppressMessage("ReSharper", "DisposeOnUsingVariable",
    Justification =
      "Native release counters are checked after explicit disposal; using protects cleanup if assertions fail.")]
  public void Migration_preparation_failure_preserves_source_and_allows_retry(int stageValue, bool remove) {
    var allocator = new TrackingNativeAllocator();
    var faults = new PreparationFaults();
    using var world = CreateRuntime().CreateWorld(allocator, faults);
    var entity = world.Create();
    world.Add(entity, new Position(new Vector3(7, 8, 9)));
    if (remove) {
      world.Add(entity, new Velocity(new Vector3(4, 5, 6)));
      world.Add<Player>(entity);
    }

    var before = world.GetStatistics();
    var location = world.RequireLocation(entity);
    faults.Arm((PreparationStage)stageValue);
    Assert.Throws<OutOfMemoryException>(() => Migrate(world, entity, remove));
    Assert.Equal(location, world.RequireLocation(entity));
    Assert.Equal(before.EntityCount, world.EntityCount);
    Assert.Equal(before.ActivePayloadBytes, world.GetStatistics().ActivePayloadBytes);
    Assert.Equal(before.ChunkCount, allocator.ActiveBlocks);
    using (var read = world.Read()) {
      Assert.Equal(new Vector3(7, 8, 9), read.Get<Position>(entity).Value);
      Assert.Equal(remove, read.Has<Velocity>(entity));
      Assert.Equal(remove, read.Has<Player>(entity));
      if (remove) {
        Assert.Equal(new Vector3(4, 5, 6), read.Get<Velocity>(entity).Value);
      }
    }

    world.ValidateInvariants();
    Migrate(world, entity, remove);
    using (var read = world.Read()) {
      Assert.Equal(new Vector3(7, 8, 9), read.Get<Position>(entity).Value);
      Assert.Equal(!remove, read.Has<Velocity>(entity));
      Assert.Equal(remove, read.Has<Player>(entity));
      if (!remove) {
        Assert.Equal(new Vector3(10, 11, 12), read.Get<Velocity>(entity).Value);
      }
    }

    world.ValidateInvariants();
    world.Dispose();
    Assert.Equal(0, allocator.ActiveBlocks);
    Assert.Equal(allocator.AllocateCalls, allocator.FreeCalls);
  }

  [Fact]
  public void Failed_source_preparation_does_not_modify_existing_destination_rows() {
    var faults = new PreparationFaults();
    var allocator = new TrackingNativeAllocator();
    using var world = CreateRuntime().CreateWorld(allocator, faults);
    var destination = world.Create();
    world.Add(destination, new Position(new Vector3(42)));
    var source = world.Create();
    var before = world.GetStatistics();
    faults.Arm(PreparationStage.SourceRemoval);
    Assert.Throws<OutOfMemoryException>(() => world.Add(source, new Position(new Vector3(99))));
    Assert.Equal(before, world.GetStatistics());
    using (var read = world.Read()) {
      Assert.Equal(new Vector3(42), read.Get<Position>(destination).Value);
      Assert.False(read.Has<Position>(source));
    }

    world.ValidateInvariants();
    world.Add(source, new Position(new Vector3(99)));
    using (var read = world.Read()) {
      Assert.Equal(new Vector3(42), read.Get<Position>(destination).Value);
      Assert.Equal(new Vector3(99), read.Get<Position>(source).Value);
    }

    world.ValidateInvariants();
  }

  private static void Migrate(World world, Entity entity, bool remove) {
    if (remove) {
      world.Remove<Velocity>(entity);
    }
    else {
      world.Add(entity, new Velocity(new Vector3(10, 11, 12)));
    }
  }

  private static void AssertMigrationsBlocked(World world, Entity entity) {
    Assert.Throws<InvalidOperationException>(() => world.Add<Velocity>(entity));
    Assert.Throws<InvalidOperationException>(() => world.Add(entity, default(Velocity)));
    Assert.Throws<InvalidOperationException>(() => world.Remove<Position>(entity));
  }
}

// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Roxy.Entities.Access;
using Roxy.Entities.Commands;
using Roxy.Entities.Diagnostics;
using Roxy.Entities.Queries;
using Roxy.Entities.Registration;
using Roxy.Entities.Tests.Fixtures;

namespace Roxy.Entities.Tests.Commands;

public sealed class RecordedOperationTests {
  [Fact]
  public void Recorded_set_uses_existing_structural_token_without_migration() {
    var runtime = CreateRuntime();
    using var world = runtime.CreateWorld();
    var entity = world.Create();
    world.Add(entity, new Health(1));
    var before = world.RequireLocation(entity);
    var value = new Health(9);
    var bytes = MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(ref value, 1));
    var record = new CommandRecord(CommandKind.Set, entity, runtime.Components.Resolve<Health>().Id, 0, bytes.Length);
    var token = world.AcquireStructural();
    try {
      Assert.Equal(PlaybackError.None, world.ApplyRecorded(token, record, bytes));
    }
    finally {
      world.Release(token);
    }

    Assert.Equal(before, world.RequireLocation(entity));
    using var read = world.Read();
    Assert.Equal(9, read.Get<Health>(entity).Value);
  }

  [Fact]
  public void Recorded_add_value_copies_exact_bytes_and_preserves_shared_columns() {
    var runtime = CreateRuntime();
    using var world = runtime.CreateWorld();
    var entity = world.Create();
    world.Add(entity, new Position(new Vector3(1, 2, 3)));
    var payload = Bytes(new Velocity(new Vector3(4, 5, 6)));
    Assert.Equal(PlaybackError.None, Apply(world, Record(CommandKind.AddValue, entity, Id<Velocity>(runtime),
      payload), payload));
    using (var read = world.Read()) {
      Assert.Equal(new Vector3(1, 2, 3), read.Get<Position>(entity).Value);
      Assert.Equal(new Vector3(4, 5, 6), read.Get<Velocity>(entity).Value);
    }

    payload.AsSpan().Clear();
    using (var read = world.Read()) {
      Assert.Equal(new Vector3(4, 5, 6), read.Get<Velocity>(entity).Value);
    }

    world.ValidateInvariants();
  }

  [Fact]
  public void Recorded_add_default_zeroes_data_without_constructor_and_adds_tags() {
    var runtime = CreateRuntime();
    using var world = runtime.CreateWorld();
    var neighbor = world.Create();
    world.Add(neighbor, new Constructed());
    var entity = world.Create();
    Assert.Equal(PlaybackError.None, Apply(world, Record(CommandKind.AddDefault, entity,
      Id<Constructed>(runtime)), []));
    Assert.Equal(PlaybackError.None, Apply(world, Record(CommandKind.AddDefault, entity,
      Id<Player>(runtime)), []));
    using (var read = world.Read()) {
      Assert.Equal(42, read.Get<Constructed>(neighbor).Value);
      Assert.Equal(0, read.Get<Constructed>(entity).Value);
      Assert.True(read.Has<Player>(entity));
    }

    world.ValidateInvariants();
  }

  [Fact]
  public void Recorded_remove_detaches_data_and_tags_and_keeps_remaining_values() {
    var runtime = CreateRuntime();
    using var world = runtime.CreateWorld();
    var entity = world.Create();
    world.Add(entity, new Position(new Vector3(7, 8, 9)));
    world.Add(entity, new Velocity(new Vector3(1)));
    world.Add<Player>(entity);
    Assert.Equal(PlaybackError.None, Apply(world, Record(CommandKind.Remove, entity, Id<Velocity>(runtime)),
      []));
    Assert.Equal(PlaybackError.None, Apply(world, Record(CommandKind.Remove, entity, Id<Player>(runtime)), []));
    using (var read = world.Read()) {
      Assert.Equal(new Vector3(7, 8, 9), read.Get<Position>(entity).Value);
      Assert.False(read.Has<Velocity>(entity));
      Assert.False(read.Has<Player>(entity));
    }

    world.ValidateInvariants();
  }

  [Fact]
  public void Recorded_destroy_repairs_swap_back_and_retires_the_handle() {
    var runtime = CreateRuntime();
    using var world = runtime.CreateWorld();
    var entities = new Entity[5];
    for (var index = 0; index < entities.Length; index++) {
      entities[index] = world.Create();
      world.Add(entities[index], new Health(index));
    }

    Assert.Equal(PlaybackError.None, Apply(world, Record(CommandKind.Destroy, entities[1], default), []));
    Assert.False(world.Exists(entities[1]));
    Assert.Equal(4u, world.EntityCount);
    using (var read = world.Read()) {
      foreach (var index in new[] { 0, 2, 3, 4 }) Assert.Equal(index, read.Get<Health>(entities[index]).Value);
    }

    world.ValidateInvariants();
  }

  [Fact]
  public void Recorded_set_never_adds_or_migrates_absent_components() {
    var runtime = CreateRuntime();
    using var world = runtime.CreateWorld();
    var entity = world.Create();
    world.Add(entity, new Position(new Vector3(1)));
    var location = world.RequireLocation(entity);
    var before = world.GetStatistics();
    var payload = Bytes(new Health(3));
    Assert.Equal(PlaybackError.ComponentAbsent, Apply(world, Record(CommandKind.Set, entity,
      Id<Health>(runtime), payload), payload));
    Assert.Equal(location, world.RequireLocation(entity));
    Assert.Equal(before, world.GetStatistics());
    using var read = world.Read();
    Assert.False(read.Has<Health>(entity));
  }

  [Fact]
  public void Strict_semantics_return_errors_without_changing_storage() {
    var runtime = CreateRuntime();
    using var world = runtime.CreateWorld();
    var entity = world.Create();
    world.Add(entity, new Position(new Vector3(7, 8, 9)));
    world.Add<Player>(entity);
    var dead = world.Create();
    world.Destroy(dead);
    var recycled = world.Create();
    Assert.Equal(dead.Index, recycled.Index);
    var location = world.RequireLocation(entity);
    var before = world.GetStatistics();
    var position = Bytes(new Position(new Vector3(99)));
    var health = Bytes(new Health(5));

    Assert.Equal(PlaybackError.ComponentAlreadyPresent, Apply(world, Record(CommandKind.AddValue, entity,
      Id<Position>(runtime), position), position));
    Assert.Equal(PlaybackError.ComponentAlreadyPresent, Apply(world, Record(CommandKind.AddDefault, entity,
      Id<Position>(runtime)), []));
    Assert.Equal(PlaybackError.ComponentAlreadyPresent, Apply(world, Record(CommandKind.AddDefault, entity,
      Id<Player>(runtime)), []));
    Assert.Equal(PlaybackError.ComponentAbsent, Apply(world, Record(CommandKind.Remove, entity,
      Id<Velocity>(runtime)), []));
    Assert.Equal(PlaybackError.ComponentAbsent, Apply(world, Record(CommandKind.Set, entity,
      Id<Health>(runtime), health), health));
    foreach (var kind in new[] { CommandKind.AddDefault, CommandKind.Remove, CommandKind.Destroy }) {
      var component = kind == CommandKind.Destroy ? default : Id<Position>(runtime);
      Assert.Equal(PlaybackError.InvalidEntity, Apply(world, Record(kind, default, component), []));
      Assert.Equal(PlaybackError.EntityNotAlive, Apply(world, Record(kind, dead, component), []));
      Assert.Equal(PlaybackError.EntityNotAlive, Apply(world, Record(kind,
        new Entity(world.Id, uint.MaxValue, 1), component), []));
    }

    Assert.Equal(PlaybackError.EntityNotAlive, Apply(world, Record(CommandKind.Set, dead,
      Id<Health>(runtime), health), health));
    Assert.Equal(location, world.RequireLocation(entity));
    Assert.Equal(before, world.GetStatistics());
    Assert.True(world.Exists(recycled));
    using (var read = world.Read()) {
      Assert.Equal(new Vector3(7, 8, 9), read.Get<Position>(entity).Value);
      Assert.True(read.Has<Player>(entity));
    }

    world.ValidateInvariants();
  }

  [Fact]
  public void Read_write_and_stale_tokens_do_not_authorize_recorded_operations() {
    var runtime = CreateRuntime();
    using var world = runtime.CreateWorld();
    var entity = world.Create();
    var record = Record(CommandKind.AddDefault, entity, Id<Health>(runtime));
    var plan = world.PrepareQuery(QueryDefinition.Create(runtime.Components, [], [], false, [], []));
    foreach (var kind in new[] { AccessKind.Read, AccessKind.Write }) {
      var token = world.AcquireQuery(plan, kind);
      try {
        Assert.Throws<InvalidOperationException>(() => world.ApplyRecorded(token, record, []));
      }
      finally {
        world.Release(token);
      }
    }

    var stale = world.AcquireStructural();
    world.Release(stale);
    Assert.Throws<InvalidOperationException>(() => world.ApplyRecorded(stale, record, []));
    Assert.Throws<InvalidOperationException>(() => world.ApplyRecorded(default, record, []));
    using (var read = world.Read()) {
      Assert.False(read.Has<Health>(entity));
    }

    world.ValidateInvariants();
  }

  [Fact]
  public void Malformed_records_are_internal_defects_and_throw() {
    var runtime = CreateRuntime();
    using var world = runtime.CreateWorld();
    using var other = runtime.CreateWorld();
    var entity = world.Create();
    world.Add(entity, new Health(1));
    var foreign = other.Create();
    var health = Bytes(new Health(2));
    var location = world.RequireLocation(entity);
    var token = world.AcquireStructural();
    try {
      Assert.Throws<ArgumentException>(() => world.ApplyRecorded(token,
        Record(CommandKind.Set, entity, Id<Health>(runtime), health), health.AsSpan(1)));
      Assert.Throws<ArgumentException>(() => world.ApplyRecorded(token,
        Record(CommandKind.Set, entity, Id<Health>(runtime)), []));
      Assert.Throws<ArgumentException>(() => world.ApplyRecorded(token,
        Record(CommandKind.Set, entity, Id<Player>(runtime)), []));
      Assert.Throws<ArgumentException>(() => world.ApplyRecorded(token,
        Record(CommandKind.Remove, entity, Id<Health>(runtime), health), health));
      Assert.Throws<ArgumentException>(() => world.ApplyRecorded(token,
        Record(CommandKind.Destroy, entity, Id<Health>(runtime)), []));
      Assert.Throws<ArgumentException>(() => world.ApplyRecorded(token,
        new CommandRecord(CommandKind.AddDefault, entity, Id<Health>(runtime), -1, 0), []));
      Assert.Throws<ArgumentException>(() => world.ApplyRecorded(token,
        Record(CommandKind.AddDefault, foreign, Id<Velocity>(runtime)), []));
      Assert.Throws<ArgumentOutOfRangeException>(() => world.ApplyRecorded(token,
        Record(CommandKind.AddDefault, entity, default), []));
      Assert.Throws<ArgumentOutOfRangeException>(() => world.ApplyRecorded(token,
        Record((CommandKind)byte.MaxValue, entity, Id<Velocity>(runtime)), []));
    }
    finally {
      world.Release(token);
    }

    Assert.Equal(location, world.RequireLocation(entity));
    using (var read = world.Read()) {
      Assert.Equal(1, read.Get<Health>(entity).Value);
    }

    world.ValidateInvariants();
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
  public void Recorded_migration_preparation_failure_preserves_source_and_allows_retry(int stageValue, bool remove) {
    var runtime = CreateRuntime();
    var faults = new PreparationFaults();
    var allocator = new TrackingNativeAllocator();
    using var world = runtime.CreateWorld(allocator, faults);
    var entity = world.Create();
    world.Add(entity, new Position(new Vector3(7, 8, 9)));
    if (remove) {
      // The tag makes the removal destination a new archetype, so every preparation stage is reached.
      world.Add(entity, new Velocity(new Vector3(4, 5, 6)));
      world.Add<Player>(entity);
    }

    var payload = Bytes(new Velocity(new Vector3(10, 11, 12)));
    var record = remove
      ? Record(CommandKind.Remove, entity, Id<Velocity>(runtime))
      : Record(CommandKind.AddValue, entity, Id<Velocity>(runtime), payload);
    var data = remove ? [] : payload;
    var location = world.RequireLocation(entity);
    var before = world.GetStatistics();
    faults.Arm((PreparationStage)stageValue);
    Assert.Throws<OutOfMemoryException>(() => Apply(world, record, data));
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
    Assert.Equal(PlaybackError.None, Apply(world, record, data));
    using (var read = world.Read()) {
      Assert.Equal(new Vector3(7, 8, 9), read.Get<Position>(entity).Value);
      Assert.Equal(!remove, read.Has<Velocity>(entity));
      Assert.Equal(remove, read.Has<Player>(entity));
      if (!remove) {
        Assert.Equal(new Vector3(10, 11, 12), read.Get<Velocity>(entity).Value);
      }
    }

    world.ValidateInvariants();
  }

  [Fact]
  public void Immediate_add_snapshots_a_value_that_aliases_a_world_column() {
    using var world = CreateRuntime().CreateWorld();
    var source = world.Create();
    world.Add(source, new Position(new Vector3(3, 4, 5)));
    var target = world.Create();
    ref readonly var aliased = ref Unsafe.NullRef<Position>();
    using (var read = world.Read()) {
      aliased = ref read.Get<Position>(source);
    }

    // The source row stays alive; only the lease ended, so the column memory remains valid for the copy.
    world.Add(target, in aliased);
    using (var read = world.Read()) {
      Assert.Equal(new Vector3(3, 4, 5), read.Get<Position>(target).Value);
      Assert.Equal(new Vector3(3, 4, 5), read.Get<Position>(source).Value);
    }

    world.ValidateInvariants();
  }

  private static PlaybackError Apply(World world, CommandRecord record, ReadOnlySpan<byte> payload) {
    var token = world.AcquireStructural();
    try {
      return world.ApplyRecorded(token, record, payload);
    }
    finally {
      world.Release(token);
    }
  }

  private static CommandRecord Record(CommandKind kind, Entity entity, ComponentTypeId component,
    byte[]? payload = null)
    => new(kind, entity, component, 0, payload?.Length ?? 0);

  private static ComponentTypeId Id<T>(Runtime runtime) where T : unmanaged, IComponent
    => runtime.Components.Resolve<T>().Id;

  private static byte[] Bytes<T>(T value) where T : unmanaged
    => MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(ref value, 1)).ToArray();
}

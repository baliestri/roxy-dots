// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Roxy.Entities.Commands;
using Roxy.Entities.Diagnostics;
using Roxy.Entities.Tests.Fixtures;

namespace Roxy.Entities.Tests.Commands;

public sealed class CommandRecordingTests {
  [Fact]
  public void Recording_copies_payload_and_reset_preserves_capacity() {
    using var world = CreateRuntime().CreateWorld();
    var entity = world.Create();
    using var commands = world.CreateCommandBuffer(2, 64);
    var value = new Health(7);
    commands.Add(entity, in value);
    value.Value = 99;
    var before = commands.GetStatistics();
    Assert.Equal(1, before.Count);
    Assert.Equal(Unsafe.SizeOf<Health>(), before.PayloadBytes);
    commands.Reset();
    var after = commands.GetStatistics();
    Assert.Equal(0, after.Count);
    Assert.Equal(0, after.PayloadBytes);
    Assert.Equal(before.CommandCapacity, after.CommandCapacity);
    Assert.Equal(before.PayloadCapacity, after.PayloadCapacity);
    Assert.Equal(1L, after.TotalRecorded);
    Assert.Equal(before.GrowthEvents, after.GrowthEvents);
    Assert.Equal(0L, after.TotalApplied);
  }

  [Fact]
  public void Recorded_payload_is_a_shallow_copy_independent_of_the_source_value() {
    using var world = CreateRuntime().CreateWorld();
    var entity = world.Create();
    using var commands = world.CreateCommandBuffer();
    var value = new Health(7);
    commands.Add(entity, in value);
    value.Value = 99;
    var record = commands.Storage.GetRecord(0);
    Assert.Equal(7, MemoryMarshal.Read<Health>(commands.Storage.GetPayload(in record)).Value);
  }

  [Fact]
  public void Records_keep_kind_component_and_consecutive_payload_offsets() {
    var runtime = CreateRuntime();
    using var world = runtime.CreateWorld();
    var entity = world.Create();
    using var commands = world.CreateCommandBuffer();
    commands.Add(entity, new Health(3));
    commands.Add<Player>(entity);
    commands.Remove<Velocity>(entity);
    commands.Set(entity, new Position(new Vector3(1, 2, 3)));
    commands.Destroy(entity);
    var storage = commands.Storage;
    Assert.Equal(5, storage.Count);
    Assert.Equal(new CommandRecord(CommandKind.AddValue, entity, runtime.Components.Resolve<Health>().Id, 0, 4),
      storage.GetRecord(0));
    Assert.Equal(new CommandRecord(CommandKind.AddDefault, entity, runtime.Components.Resolve<Player>().Id, 4, 0),
      storage.GetRecord(1));
    Assert.Equal(new CommandRecord(CommandKind.Remove, entity, runtime.Components.Resolve<Velocity>().Id, 4, 0),
      storage.GetRecord(2));
    Assert.Equal(new CommandRecord(CommandKind.Set, entity, runtime.Components.Resolve<Position>().Id, 4,
      Unsafe.SizeOf<Position>()), storage.GetRecord(3));
    Assert.Equal(new CommandRecord(CommandKind.Destroy, entity, default, 4 + Unsafe.SizeOf<Position>(), 0),
      storage.GetRecord(4));
    var set = storage.GetRecord(3);
    Assert.Equal(new Vector3(1, 2, 3), MemoryMarshal.Read<Position>(storage.GetPayload(in set)).Value);
    Assert.Throws<ArgumentOutOfRangeException>(() => storage.GetRecord(-1));
    Assert.Throws<ArgumentOutOfRangeException>(() => storage.GetRecord(5));
    Assert.Throws<ArgumentOutOfRangeException>(() => storage.GetPayload(set with { PayloadOffset = 8 }));
  }

  [Fact]
  public void Recording_is_allowed_while_world_and_query_scopes_are_active() {
    using var world = CreateRuntime().CreateWorld();
    var entity = world.Create();
    world.Add(entity, new Position(new Vector3(1)));
    using var commands = world.CreateCommandBuffer();
    using (var read = world.Read()) {
      commands.Set(entity, new Position(read.Get<Position>(entity).Value + Vector3.One));
    }

    using (var write = world.Write()) {
      write.Get<Position>(entity).Value = new Vector3(5);
      commands.Add<Player>(entity);
    }

    var query = world.Query().Write<Position>().Prepare();
    using (var scope = query.Write()) {
      foreach (var chunk in scope) {
        foreach (var current in chunk.Entities) commands.Remove<Position>(current);
      }
    }

    Assert.Equal(3, commands.GetStatistics().Count);
    using (var read = world.Read()) {
      Assert.Equal(new Vector3(5), read.Get<Position>(entity).Value);
      Assert.False(read.Has<Player>(entity));
    }

    world.ValidateInvariants();
  }

  [Fact]
  public void Recording_rejects_invalid_handles_foreign_entities_unregistered_types_and_tag_values() {
    using var world = CreateRuntime().CreateWorld();
    using var other = CreateRuntime().CreateWorld();
    var entity = world.Create();
    var foreign = other.Create();
    using var commands = world.CreateCommandBuffer();
    foreach (var invalid in new[] { default, new Entity(world.Id, 0, 0) }) {
      Assert.Throws<InvalidOperationException>(() => commands.Add<Health>(invalid));
      Assert.Throws<InvalidOperationException>(() => commands.Add(invalid, new Health(1)));
      Assert.Throws<InvalidOperationException>(() => commands.Remove<Health>(invalid));
      Assert.Throws<InvalidOperationException>(() => commands.Set(invalid, new Health(1)));
      Assert.Throws<InvalidOperationException>(() => commands.Destroy(invalid));
    }

    // Identity is validated before component registration, matching the immediate APIs.
    Assert.Throws<ArgumentException>(() => commands.Add<Value<int>>(foreign));
    Assert.Throws<ArgumentException>(() => commands.Set(foreign, new Value<int>(1)));
    Assert.Throws<ArgumentException>(() => commands.Destroy(foreign));
    Assert.Throws<InvalidOperationException>(() => commands.Add<Value<int>>(entity));
    Assert.Throws<InvalidOperationException>(() => commands.Remove<Value<int>>(entity));
    Assert.Throws<InvalidOperationException>(() => commands.Add(entity, default(Player)));
    Assert.Throws<InvalidOperationException>(() => commands.Set(entity, default(Player)));
    var statistics = commands.GetStatistics();
    Assert.Equal(0, statistics.Count);
    Assert.Equal(0, statistics.PayloadBytes);
    Assert.Equal(0L, statistics.TotalRecorded);
    Assert.Equal(0L, world.RecordedCommandCount);
  }

  [Fact]
  public void Stale_handles_and_conflicting_commands_are_accepted_until_playback() {
    using var world = CreateRuntime().CreateWorld();
    var stale = world.Create();
    world.Destroy(stale);
    var entity = world.Create();
    world.Add(entity, new Health(1));
    var location = world.RequireLocation(entity);
    var before = world.GetStatistics();
    using var commands = world.CreateCommandBuffer();
    commands.Set(stale, new Health(2));
    commands.Add(entity, new Health(3));
    commands.Add<Health>(entity);
    commands.Remove<Velocity>(entity);
    commands.Destroy(entity);
    commands.Set(entity, new Health(4));
    commands.Destroy(entity);
    Assert.Equal(7, commands.GetStatistics().Count);
    // Recording counts the commands but never touches storage until playback.
    Assert.Equal(before with { CommandsRecorded = before.CommandsRecorded + 7 }, world.GetStatistics());
    Assert.Equal(location, world.RequireLocation(entity));
    using var read = world.Read();
    Assert.Equal(1, read.Get<Health>(entity).Value);
  }

  [Fact]
  public void Zero_capacity_buffer_allocates_nothing_until_the_first_record() {
    using var world = CreateRuntime().CreateWorld();
    var entity = world.Create();
    using var commands = world.CreateCommandBuffer();
    Assert.Equal(new CommandBufferStatistics(0, 0, 0, 0, 0, 0, 0), commands.GetStatistics());
    commands.Add<Player>(entity);
    Assert.Equal(new CommandBufferStatistics(1, 8, 0, 0, 1, 1, 0), commands.GetStatistics());
    commands.Add(entity, new Health(1));
    Assert.Equal(new CommandBufferStatistics(2, 8, 4, 8, 2, 2, 0), commands.GetStatistics());
  }

  [Fact]
  public void Exact_capacity_does_not_grow_and_the_next_record_grows_both_arrays_once() {
    using var world = CreateRuntime().CreateWorld();
    var entity = world.Create();
    using var commands = world.CreateCommandBuffer(8, 32);
    Assert.Equal(new CommandBufferStatistics(0, 8, 0, 32, 2, 0, 0), commands.GetStatistics());
    for (var index = 0; index < 8; index++) commands.Add(entity, new Health(index + 1));
    Assert.Equal(new CommandBufferStatistics(8, 8, 32, 32, 2, 8, 0), commands.GetStatistics());
    commands.Add(entity, new Health(9));
    // Each array grows to max(required, twice the previous, 8): records max(9, 16, 8), payload max(36, 64, 8).
    Assert.Equal(new CommandBufferStatistics(9, 16, 36, 64, 4, 9, 0), commands.GetStatistics());
    for (var index = 0; index < 9; index++) {
      var record = commands.Storage.GetRecord(index);
      Assert.Equal(index + 1, MemoryMarshal.Read<Health>(commands.Storage.GetPayload(in record)).Value);
    }
  }

  [Fact]
  public void Ensure_capacity_counts_one_event_per_replaced_array_and_never_shrinks() {
    using var world = CreateRuntime().CreateWorld();
    // A requested capacity below the minimum still reserves 8 elements per array.
    using var commands = world.CreateCommandBuffer(2, 8);
    Assert.Equal(new CommandBufferStatistics(0, 8, 0, 8, 2, 0, 0), commands.GetStatistics());
    commands.EnsureCapacity(8, 8);
    commands.EnsureCapacity(1, 0);
    Assert.Equal(new CommandBufferStatistics(0, 8, 0, 8, 2, 0, 0), commands.GetStatistics());
    commands.EnsureCapacity(10, 8);
    Assert.Equal(new CommandBufferStatistics(0, 16, 0, 8, 3, 0, 0), commands.GetStatistics());
    commands.EnsureCapacity(11, 100);
    var statistics = commands.GetStatistics();
    Assert.Equal(new CommandBufferStatistics(0, 16, 0, 100, 4, 0, 0), statistics);
    Assert.Equal(4L, statistics.GrowthEvents);
    Assert.Equal(0L, statistics.TotalApplied);
    Assert.Throws<ArgumentOutOfRangeException>(() => commands.EnsureCapacity(-1, 0));
    Assert.Throws<ArgumentOutOfRangeException>(() => commands.EnsureCapacity(0, -1));
    Assert.Throws<ArgumentOutOfRangeException>(() => commands.EnsureCapacity(Array.MaxLength + 1, 0));
    Assert.Throws<ArgumentOutOfRangeException>(() => world.CreateCommandBuffer(-1));
    Assert.Throws<ArgumentOutOfRangeException>(() => world.CreateCommandBuffer(0, -1));
    Assert.Equal(new CommandBufferStatistics(0, 16, 0, 100, 4, 0, 0), commands.GetStatistics());
  }

  [Theory]
  [InlineData((int)PreparationStage.CommandRecords)]
  [InlineData((int)PreparationStage.CommandPayload)]
  public void Failed_growth_publishes_no_partial_record_and_allows_retry(int stageValue) {
    var faults = new PreparationFaults();
    using var world = CreateRuntime().CreateWorld(new TrackingNativeAllocator(), faults);
    var entity = world.Create();
    using var commands = world.CreateCommandBuffer(8, 32);
    for (var index = 0; index < 8; index++) commands.Add(entity, new Health(index));
    var before = commands.GetStatistics();
    // The ninth record needs both arrays to grow; either allocation failing must publish neither.
    faults.Arm((PreparationStage)stageValue);
    Assert.Throws<OutOfMemoryException>(() => commands.Add(entity, new Health(8)));
    Assert.Equal(before, commands.GetStatistics());
    Assert.Equal(8L, world.RecordedCommandCount);
    Assert.Equal(CommandBufferState.Recording, commands.State);
    var last = commands.Storage.GetRecord(7);
    Assert.Equal(7, MemoryMarshal.Read<Health>(commands.Storage.GetPayload(in last)).Value);
    commands.Add(entity, new Health(8));
    Assert.Equal(new CommandBufferStatistics(9, 16, 36, 64, 4, 9, 0), commands.GetStatistics());
    Assert.Equal(9L, world.RecordedCommandCount);
    var ninth = commands.Storage.GetRecord(8);
    Assert.Equal(8, MemoryMarshal.Read<Health>(commands.Storage.GetPayload(in ninth)).Value);
  }

  [Fact]
  public void World_counter_accumulates_across_buffers_and_survives_reset() {
    using var world = CreateRuntime().CreateWorld();
    using var other = CreateRuntime().CreateWorld();
    var entity = world.Create();
    using var first = world.CreateCommandBuffer();
    using var second = world.CreateCommandBuffer();
    first.Add<Player>(entity);
    first.Destroy(entity);
    second.Set(entity, new Health(1));
    first.Reset();
    first.Reset();
    Assert.Equal(3L, world.RecordedCommandCount);
    Assert.Equal(0L, other.RecordedCommandCount);
    Assert.Equal(2L, first.GetStatistics().TotalRecorded);
    Assert.Equal(CommandBufferState.Recording, first.State);
  }

  [Fact]
  [SuppressMessage("ReSharper", "DisposeOnUsingVariable",
    Justification = "The test disposes the buffer explicitly to verify idempotence; using keeps cleanup on failure.")]
  public void Disposed_buffer_keeps_state_readable_and_rejects_every_operation() {
    using var world = CreateRuntime().CreateWorld();
    var entity = world.Create();
    using var commands = world.CreateCommandBuffer(4, 16);
    commands.Add<Player>(entity);
    commands.Dispose();
    commands.Dispose();
    Assert.Equal(CommandBufferState.Disposed, commands.State);
    Assert.Throws<ObjectDisposedException>(() => commands.GetStatistics());
    Assert.Throws<ObjectDisposedException>(commands.Reset);
    Assert.Throws<ObjectDisposedException>(() => commands.EnsureCapacity(1, 1));
    Assert.Throws<ObjectDisposedException>(() => commands.Add<Player>(entity));
    Assert.Throws<ObjectDisposedException>(() => commands.Add(entity, new Health(1)));
    Assert.Throws<ObjectDisposedException>(() => commands.Remove<Player>(entity));
    Assert.Throws<ObjectDisposedException>(() => commands.Set(entity, new Health(1)));
    Assert.Throws<ObjectDisposedException>(() => commands.Destroy(entity));
    Assert.True(world.Exists(entity));
  }

  [Fact]
  [SuppressMessage("ReSharper", "DisposeOnUsingVariable",
    Justification = "The test disposes the World before the buffer; using keeps cleanup if an assertion fails.")]
  public void Buffer_outlives_its_world_for_reset_reserve_and_dispose_but_not_recording() {
    var world = CreateRuntime().CreateWorld();
    using var early = world.CreateCommandBuffer();
    using var late = world.CreateCommandBuffer();
    var entity = world.Create();
    late.Add<Player>(entity);
    early.Dispose();
    world.Dispose();
    Assert.Throws<ObjectDisposedException>(() => world.CreateCommandBuffer());
    Assert.Throws<ObjectDisposedException>(() => late.Add<Player>(entity));
    Assert.Throws<ObjectDisposedException>(() => late.Set(entity, new Health(1)));
    Assert.Throws<ObjectDisposedException>(() => late.Destroy(entity));
    Assert.Equal(1, late.GetStatistics().Count);
    late.Reset();
    late.EnsureCapacity(16, 16);
    Assert.Equal(new CommandBufferStatistics(0, 16, 0, 16, 3, 1, 0), late.GetStatistics());
    late.Dispose();
    Assert.Equal(CommandBufferState.Disposed, late.State);
    Assert.Equal(CommandBufferState.Disposed, early.State);
  }

  [Theory]
  [InlineData(CommandBufferState.Recording, null, null)]
  [InlineData(CommandBufferState.Playing, typeof(InvalidOperationException), typeof(InvalidOperationException))]
  [InlineData(CommandBufferState.Completed, typeof(InvalidOperationException), null)]
  [InlineData(CommandBufferState.Faulted, typeof(InvalidOperationException), null)]
  [InlineData(CommandBufferState.Disposed, typeof(ObjectDisposedException), null)]
  public void State_guards_reject_the_documented_states(CommandBufferState state, Type? recording, Type? playing) {
    AssertGuard(recording, () => CommandBuffer.RequireRecording(state));
    AssertGuard(playing, () => CommandBuffer.RequireNotPlaying(state));
  }

  private static void AssertGuard(Type? expected, Action guard) {
    if (expected is null) {
      guard();
    }
    else {
      Assert.Throws(expected, guard);
    }
  }
}

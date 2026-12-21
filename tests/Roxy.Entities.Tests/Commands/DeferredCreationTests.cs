// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Diagnostics;
using Roxy.Entities.Tests.Fixtures;

namespace Roxy.Entities.Tests.Commands;

/// <summary>Exercises entity creation recorded in a command buffer and the resolution of what it created.</summary>
public sealed class DeferredCreationTests {
  private const int COMMANDS = 64;

  [Fact]
  public void Recorded_creation_creates_an_empty_entity_at_playback_and_resolves_to_it() {
    using var world = CreateRuntime().CreateWorld();
    using var commands = world.CreateCommandBuffer();
    var deferred = commands.Create();
    // Nothing exists until playback.
    Assert.Equal(0u, world.EntityCount);
    Assert.False(commands.TryResolve(deferred, out var unresolved));
    Assert.Equal(default, unresolved);
    Assert.Throws<InvalidOperationException>(() => commands.Resolve(deferred));

    var result = commands.Playback();

    Assert.Equal(new PlaybackResult(1, -1, PlaybackError.None), result);
    var entity = commands.Resolve(deferred);
    Assert.True(world.Exists(entity));
    Assert.True(commands.TryResolve(deferred, out var same));
    Assert.Equal(entity, same);
    Assert.Equal(1u, world.EntityCount);
    world.ValidateInvariants();
  }

  [Fact]
  public void Every_creation_resolves_to_its_own_entity() {
    using var world = CreateRuntime().CreateWorld();
    using var commands = world.CreateCommandBuffer();
    var first = commands.Create();
    var second = commands.Create();
    Assert.NotEqual(first, second);
    Assert.True(first != second);
    Assert.Equal(first, first);
    Assert.True(commands.Playback().Succeeded);
    Assert.NotEqual(commands.Resolve(first), commands.Resolve(second));
    Assert.Equal(2u, world.EntityCount);
  }

  [Fact]
  public void Reset_invalidates_earlier_deferred_entities() {
    using var world = CreateRuntime().CreateWorld();
    using var commands = world.CreateCommandBuffer();
    var stale = commands.Create();
    commands.Playback();
    commands.Reset();
    Assert.False(commands.TryResolve(stale, out var _));
    Assert.Throws<InvalidOperationException>(() => commands.Resolve(stale));
    var fresh = commands.Create();
    commands.Playback();
    Assert.True(commands.TryResolve(fresh, out var _));
    // The stale handle has the same position as the fresh one and must still not resolve.
    Assert.False(commands.TryResolve(stale, out var _));
    Assert.NotEqual(stale, fresh);
  }

  [Fact]
  public void Foreign_and_default_deferred_entities_do_not_resolve() {
    using var world = CreateRuntime().CreateWorld();
    using var commands = world.CreateCommandBuffer();
    using var other = world.CreateCommandBuffer();
    var own = commands.Create();
    var foreign = other.Create();
    other.Playback();
    commands.Playback();
    Assert.True(commands.TryResolve(own, out var _));
    Assert.False(commands.TryResolve(foreign, out var _));
    Assert.False(commands.TryResolve(default, out var _));
    Assert.Throws<InvalidOperationException>(() => commands.Resolve(foreign));
    Assert.Throws<InvalidOperationException>(() => commands.Resolve(default));
  }

  [Fact]
  public void Resolution_survives_disposal_like_the_last_result() {
    using var world = CreateRuntime().CreateWorld();
    var commands = world.CreateCommandBuffer();
    var deferred = commands.Create();
    commands.Playback();
    commands.Dispose();
    Assert.True(world.Exists(commands.Resolve(deferred)));
  }

  [Fact]
  public void Resolving_a_created_entity_that_was_destroyed_later_returns_its_dead_handle() {
    using var world = CreateRuntime().CreateWorld();
    using var commands = world.CreateCommandBuffer();
    var deferred = commands.Create();
    commands.Playback();
    var entity = commands.Resolve(deferred);
    world.Destroy(entity);
    Assert.Equal(entity, commands.Resolve(deferred));
    Assert.False(world.Exists(entity));
  }

  [Fact]
  public void Creation_requires_the_recording_state() {
    using var world = CreateRuntime().CreateWorld();
    var commands = world.CreateCommandBuffer();
    commands.Playback();
    Assert.Throws<InvalidOperationException>(() => commands.Create());
    commands.Dispose();
    Assert.Throws<ObjectDisposedException>(() => commands.Create());
  }

  [Fact]
  public void Creation_requires_a_live_World() {
    var world = CreateRuntime().CreateWorld();
    using var commands = world.CreateCommandBuffer();
    world.Dispose();
    Assert.Throws<ObjectDisposedException>(() => commands.Create());
    Assert.Equal(0, commands.GetStatistics().Count);
  }

  [Fact]
  public void Creation_counts_as_a_recorded_and_executed_command() {
    using var world = CreateRuntime().CreateWorld();
    using var commands = world.CreateCommandBuffer();
    commands.Create();
    commands.Create();
    Assert.Equal(2, commands.GetStatistics().Count);
    Assert.Equal(2, world.GetStatistics().CommandsRecorded);
    Assert.Equal(0, world.GetStatistics().CommandsExecuted);
    commands.Playback();
    Assert.Equal(2, world.GetStatistics().CommandsExecuted);
  }

  [Fact]
  public void Creation_that_runs_out_of_memory_faults_the_buffer_and_does_not_resolve() {
    var faults = new PreparationFaults();
    var allocator = new TrackingNativeAllocator();
    using var world = CreateRuntime().CreateWorld(allocator, faults);
    using var commands = world.CreateCommandBuffer();
    var first = commands.Create();
    var second = commands.Create();
    // The first entity of a World needs the first chunk of the empty archetype.
    faults.Arm(PreparationStage.NativePayload);
    var result = commands.Playback();
    faults.Disarm();

    Assert.Equal(new PlaybackResult(0, 0, PlaybackError.ResourceExhausted), result);
    Assert.Equal(CommandBufferState.Faulted, commands.State);
    Assert.False(commands.TryResolve(first, out var _));
    Assert.False(commands.TryResolve(second, out var _));
    Assert.Throws<InvalidOperationException>(() => commands.Resolve(first));
    Assert.Equal(0u, world.EntityCount);
    world.ValidateInvariants();
  }

  [Fact]
  public void Recording_creations_into_reserved_capacity_after_reset_allocates_nothing() {
    using var world = CreateRuntime().CreateWorld();
    using var commands = world.CreateCommandBuffer(COMMANDS);
    RecordCreations(commands);
    var reserved = commands.GetStatistics();
    var before = AllocationMeasurement.Start();
    for (var iteration = 0; iteration < 16; iteration++) RecordCreations(commands);
    var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
    var after = commands.GetStatistics();
    Assert.Equal(0L, allocated);
    Assert.Equal(COMMANDS, after.Count);
    Assert.Equal(reserved.CommandCapacity, after.CommandCapacity);
    Assert.Equal(reserved.GrowthEvents, after.GrowthEvents);
  }

  [Fact]
  public void Growing_past_the_reserved_capacity_keeps_every_creation_resolvable() {
    using var world = CreateRuntime().CreateWorld();
    using var commands = world.CreateCommandBuffer();
    var deferred = new DeferredEntity[COMMANDS * 4];
    for (var index = 0; index < deferred.Length; index++) deferred[index] = commands.Create();
    Assert.True(commands.Playback().Succeeded);
    var entities = deferred.Select(commands.Resolve).ToHashSet();
    Assert.Equal(deferred.Length, entities.Count);
    Assert.All(entities, entity => Assert.True(world.Exists(entity)));
  }

  private static void RecordCreations(CommandBuffer commands) {
    commands.Reset();
    for (var index = 0; index < COMMANDS; index++) commands.Create();
  }
}

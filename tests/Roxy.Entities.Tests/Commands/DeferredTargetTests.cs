// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Numerics;
using System.Runtime.CompilerServices;
using Roxy.Entities.Tests.Fixtures;

namespace Roxy.Entities.Tests.Commands;

/// <summary>Exercises commands that target an entity whose creation is recorded in the same buffer.</summary>
public sealed class DeferredTargetTests {
  private const int ENTITIES = 32;

  public static TheoryData<string> Overloads => ["AddDefault", "AddValue", "Set", "Remove", "Destroy"];

  [Fact]
  public void Commands_on_a_deferred_entity_apply_to_the_created_entity() {
    using var world = CreateRuntime().CreateWorld();
    using var commands = world.CreateCommandBuffer();
    var deferred = commands.Create();
    commands.Add(deferred, new Position(new Vector3(1, 2, 3)));
    commands.Add<Player>(deferred);
    commands.Add<Health>(deferred);
    commands.Set(deferred, new Health(7));
    commands.Remove<Player>(deferred);

    var result = commands.Playback();

    Assert.Equal(new PlaybackResult(6, -1, PlaybackError.None), result);
    var entity = commands.Resolve(deferred);
    using (var read = world.Read()) {
      Assert.Equal(new Vector3(1, 2, 3), read.Get<Position>(entity).Value);
      Assert.Equal(7, read.Get<Health>(entity).Value);
      Assert.False(read.Has<Player>(entity));
    }

    Assert.Equal(1u, world.EntityCount);
    world.ValidateInvariants();
  }

  [Fact]
  public void Deferred_and_existing_targets_mix_in_recorded_order() {
    using var world = CreateRuntime().CreateWorld();
    var existing = world.Create();
    using var commands = world.CreateCommandBuffer();
    var first = commands.Create();
    commands.Add(existing, new Health(1));
    var second = commands.Create();
    commands.Add(second, new Health(2));
    commands.Add(first, new Health(3));
    commands.Set(existing, new Health(4));

    Assert.True(commands.Playback().Succeeded);

    using var read = world.Read();
    Assert.Equal(4, read.Get<Health>(existing).Value);
    Assert.Equal(3, read.Get<Health>(commands.Resolve(first)).Value);
    Assert.Equal(2, read.Get<Health>(commands.Resolve(second)).Value);
  }

  [Fact]
  public void Destroying_a_deferred_entity_then_using_it_fails_like_any_dead_entity() {
    using var world = CreateRuntime().CreateWorld();
    using var commands = world.CreateCommandBuffer();
    var deferred = commands.Create();
    commands.Destroy(deferred);
    commands.Add(deferred, new Health(1));

    Assert.Equal(new PlaybackResult(2, 2, PlaybackError.EntityNotAlive), commands.Playback());

    Assert.Equal(CommandBufferState.Faulted, commands.State);
    // The creation was applied, so it still resolves, to a handle that is no longer alive.
    Assert.True(commands.TryResolve(deferred, out var entity));
    Assert.False(world.Exists(entity));
    Assert.Equal(0u, world.EntityCount);
    world.ValidateInvariants();
  }

  [Fact]
  public void Failure_keeps_the_applied_prefix_and_its_entities_resolvable() {
    using var world = CreateRuntime().CreateWorld();
    using var commands = world.CreateCommandBuffer();
    var applied = commands.Create();
    commands.Add(applied, new Health(5));
    commands.Add(applied, new Health(6));
    var skipped = commands.Create();
    commands.Add(skipped, new Health(7));

    Assert.Equal(new PlaybackResult(2, 2, PlaybackError.ComponentAlreadyPresent), commands.Playback());

    var entity = commands.Resolve(applied);
    using (var read = world.Read()) {
      Assert.Equal(5, read.Get<Health>(entity).Value);
    }

    Assert.False(commands.TryResolve(skipped, out var _));
    Assert.Throws<InvalidOperationException>(() => commands.Resolve(skipped));
    // There is no rollback: the entity of the applied prefix stays, so the caller can clean it up.
    Assert.Equal(1u, world.EntityCount);
    world.Destroy(entity);
    world.ValidateInvariants();
  }

  [Fact]
  public void Semantic_errors_on_a_deferred_entity_are_decided_at_playback() {
    using var world = CreateRuntime().CreateWorld();
    using var commands = world.CreateCommandBuffer();
    var deferred = commands.Create();
    commands.Remove<Health>(deferred);
    Assert.Equal(new PlaybackResult(1, 1, PlaybackError.ComponentAbsent), commands.Playback());
    commands.Reset();
    deferred = commands.Create();
    commands.Set(deferred, new Health(1));
    Assert.Equal(new PlaybackResult(1, 1, PlaybackError.ComponentAbsent), commands.Playback());
  }

  [Theory]
  [MemberData(nameof(Overloads))]
  public void Recording_rejects_a_deferred_entity_of_another_buffer(string overload) {
    using var world = CreateRuntime().CreateWorld();
    using var commands = world.CreateCommandBuffer();
    using var other = world.CreateCommandBuffer();
    var foreign = other.Create();
    Assert.Throws<ArgumentException>(() => Record(commands, overload, foreign));
    Assert.Equal(0, commands.GetStatistics().Count);
  }

  [Theory]
  [MemberData(nameof(Overloads))]
  public void Recording_rejects_a_deferred_entity_of_an_earlier_recording(string overload) {
    using var world = CreateRuntime().CreateWorld();
    using var commands = world.CreateCommandBuffer();
    var stale = commands.Create();
    commands.Reset();
    commands.Create();
    Assert.Throws<InvalidOperationException>(() => Record(commands, overload, stale));
    Assert.Equal(1, commands.GetStatistics().Count);
  }

  [Theory]
  [MemberData(nameof(Overloads))]
  public void Recording_rejects_the_default_deferred_entity(string overload) {
    using var world = CreateRuntime().CreateWorld();
    using var commands = world.CreateCommandBuffer();
    Assert.Throws<InvalidOperationException>(() => Record(commands, overload, default));
    Assert.Equal(0, commands.GetStatistics().Count);
  }

  [Theory]
  [MemberData(nameof(Overloads))]
  public void Recording_on_a_deferred_entity_requires_the_recording_state(string overload) {
    using var world = CreateRuntime().CreateWorld();
    using var commands = world.CreateCommandBuffer();
    var deferred = commands.Create();
    commands.Playback();
    Assert.Throws<InvalidOperationException>(() => Record(commands, overload, deferred));
  }

  [Fact]
  public void Tags_carry_no_value_on_a_deferred_entity_either() {
    using var world = CreateRuntime().CreateWorld();
    using var commands = world.CreateCommandBuffer();
    var deferred = commands.Create();
    Assert.Throws<InvalidOperationException>(() => commands.Add(deferred, new Player()));
    Assert.Throws<InvalidOperationException>(() => commands.Set(deferred, new Player()));
    Assert.Equal(1, commands.GetStatistics().Count);
  }

  [Fact]
  public void Recording_creations_with_values_into_reserved_capacity_allocates_nothing() {
    using var world = CreateRuntime().CreateWorld();
    using var commands = world.CreateCommandBuffer(ENTITIES * 2, ENTITIES * Unsafe.SizeOf<Health>());
    var value = new Health(3);
    RecordSpawns(commands, in value);
    var reserved = commands.GetStatistics();
    var before = AllocationMeasurement.Start();
    for (var iteration = 0; iteration < 16; iteration++) RecordSpawns(commands, in value);
    var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
    Assert.Equal(0L, allocated);
    Assert.Equal(reserved.GrowthEvents, commands.GetStatistics().GrowthEvents);
    Assert.True(commands.Playback().Succeeded);
    Assert.Equal((uint)ENTITIES, world.EntityCount);
  }

  private static void RecordSpawns(CommandBuffer commands, in Health value) {
    commands.Reset();
    for (var index = 0; index < ENTITIES; index++) commands.Add(commands.Create(), in value);
  }

  private static void Record(CommandBuffer commands, string overload, DeferredEntity target) {
    switch (overload) {
      case "AddDefault":
        commands.Add<Health>(target);
        break;
      case "AddValue":
        commands.Add(target, new Health(1));
        break;
      case "Set":
        commands.Set(target, new Health(1));
        break;
      case "Remove":
        commands.Remove<Health>(target);
        break;
      case "Destroy":
        commands.Destroy(target);
        break;
      default:
        throw new ArgumentOutOfRangeException(nameof(overload), overload, "Unknown overload.");
    }
  }
}

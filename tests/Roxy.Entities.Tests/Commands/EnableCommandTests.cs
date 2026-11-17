// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Tests.Fixtures;
using static Roxy.Entities.Tests.Fixtures.EnableableComponents;

namespace Roxy.Entities.Tests.Commands;

/// <summary>Exercises enabling and disabling a component as a recorded command.</summary>
public sealed class EnableCommandTests {
  [Fact]
  public void Recorded_state_is_applied_at_playback_and_not_before() {
    using var world = CreateEnableableRuntime().CreateWorld();
    var entity = world.Create();
    world.Add(entity, new Stunned(1));
    world.Add<Visible>(entity);
    using var commands = world.CreateCommandBuffer();
    commands.SetEnabled<Stunned>(entity, false);
    commands.SetEnabled<Visible>(entity, false);
    commands.SetEnabled<Visible>(entity, true);
    Assert.Equal((true, true), States(world, entity));
    Assert.Equal(new PlaybackResult(3, -1, PlaybackError.None), commands.Playback());
    // The last recorded state of each component wins, and the data is untouched.
    Assert.Equal((false, true), States(world, entity));
    using var read = world.Read();
    Assert.Equal(1, read.Get<Stunned>(entity).Seconds);
  }

  [Fact]
  public void Deferred_entity_is_created_filled_and_disabled_in_one_playback() {
    using var world = CreateEnableableRuntime().CreateWorld();
    using var commands = world.CreateCommandBuffer();
    var deferred = commands.Create();
    commands.Add(deferred, new Stunned(4));
    commands.Add<Visible>(deferred);
    commands.SetEnabled<Stunned>(deferred, false);
    Assert.True(commands.Playback().Succeeded);
    var entity = commands.Resolve(deferred);
    Assert.Equal((false, true), States(world, entity));
    world.ValidateInvariants();
  }

  [Fact]
  public void State_commands_keep_their_order_among_structural_ones() {
    using var world = CreateEnableableRuntime().CreateWorld();
    var entity = world.Create();
    world.Add(entity, new Stunned(1));
    world.Add<Visible>(entity);
    using var commands = world.CreateCommandBuffer();
    // Disabled, then removed and added again: the component comes back enabled.
    commands.SetEnabled<Stunned>(entity, false);
    commands.Remove<Stunned>(entity);
    commands.Add(entity, new Stunned(2));
    // Disabled after a migration caused by another component.
    commands.Add(entity, new Health(1));
    commands.SetEnabled<Visible>(entity, false);
    Assert.True(commands.Playback().Succeeded);
    Assert.Equal((true, false), States(world, entity));
    world.ValidateInvariants();
  }

  [Fact]
  public void Absent_component_and_dead_entity_fail_playback_and_keep_the_applied_prefix() {
    using var world = CreateEnableableRuntime().CreateWorld();
    var entity = world.Create();
    world.Add(entity, new Stunned(1));
    var dead = world.Create();
    world.Add(dead, new Stunned(1));
    world.Destroy(dead);
    using var commands = world.CreateCommandBuffer();
    commands.SetEnabled<Stunned>(entity, false);
    commands.SetEnabled<Visible>(entity, false);
    commands.SetEnabled<Stunned>(entity, true);
    Assert.Equal(new PlaybackResult(1, 1, PlaybackError.ComponentAbsent), commands.Playback());
    Assert.False(IsEnabled<Stunned>(world, entity));

    commands.Reset();
    commands.SetEnabled<Stunned>(dead, true);
    Assert.Equal(new PlaybackResult(0, 0, PlaybackError.EntityNotAlive), commands.Playback());

    // A component removed earlier in the same playback is absent by the time its state is set.
    commands.Reset();
    commands.Remove<Stunned>(entity);
    commands.SetEnabled<Stunned>(entity, true);
    Assert.Equal(new PlaybackResult(1, 1, PlaybackError.ComponentAbsent), commands.Playback());
    world.ValidateInvariants();
  }

  [Fact]
  public void Recording_is_allowed_while_access_is_held_and_rejects_foreign_targets() {
    var runtime = CreateEnableableRuntime();
    using var world = runtime.CreateWorld();
    using var other = runtime.CreateWorld();
    var entity = world.Create();
    world.Add(entity, new Stunned(1));
    using var commands = world.CreateCommandBuffer();
    using var otherCommands = other.CreateCommandBuffer();
    var foreignDeferred = otherCommands.Create();
    using (world.Read()) {
      commands.SetEnabled<Stunned>(entity, false);
    }

    using (world.Write()) {
      commands.SetEnabled<Stunned>(entity, false);
    }

    Assert.Throws<ArgumentException>(() => commands.SetEnabled<Stunned>(other.Create(), false));
    Assert.Throws<InvalidOperationException>(() => commands.SetEnabled<Stunned>(default(Entity), false));
    Assert.Throws<ArgumentException>(() => commands.SetEnabled<Stunned>(foreignDeferred, false));
    Assert.Throws<InvalidOperationException>(() => commands.SetEnabled<Stunned>(default(DeferredEntity), false));
    Assert.Equal(2, commands.GetStatistics().Count);
    Assert.True(commands.Playback().Succeeded);
    Assert.False(IsEnabled<Stunned>(world, entity));
  }

  [Fact]
  public void State_commands_count_as_recorded_and_executed_and_stamp_the_component() {
    using var world = CreateEnableableRuntime().CreateWorld();
    var entity = world.Create();
    world.Add(entity, new Stunned(1));
    world.Add<Visible>(entity);
    var before = world.GetStatistics();
    using var commands = world.CreateCommandBuffer();
    commands.SetEnabled<Stunned>(entity, false);
    commands.SetEnabled<Visible>(entity, true);
    var stunned = world.GetColumnVersion<Stunned>(entity);
    var visible = world.GetColumnVersion<Visible>(entity);
    Assert.Equal(before.CommandsRecorded + 2, world.GetStatistics().CommandsRecorded);
    Assert.Equal(before.CommandsExecuted, world.GetStatistics().CommandsExecuted);
    Assert.True(commands.Playback().Succeeded);
    Assert.Equal(before.CommandsExecuted + 2, world.GetStatistics().CommandsExecuted);
    Assert.True(world.GetColumnVersion<Stunned>(entity) > stunned);
    // Setting the state it already had is still a write.
    Assert.True(world.GetColumnVersion<Visible>(entity) > visible);
    Assert.Equal(world.ChangeVersion, world.GetColumnVersion<Visible>(entity));
    // Nothing structural happened.
    Assert.Equal(before.ArchetypeCount, world.GetStatistics().ArchetypeCount);
    Assert.Equal(before.ChunkCount, world.GetStatistics().ChunkCount);
  }

  [Fact]
  public void Recording_and_playback_within_capacity_allocate_nothing() {
    using var world = CreateEnableableRuntime().CreateWorld();
    var entity = world.Create();
    world.Add(entity, new Stunned(1));
    using var commands = world.CreateCommandBuffer(64, 64);
    for (var iteration = 0; iteration < 128; iteration++) RecordAndPlay(commands, entity, iteration);
    var before = AllocationMeasurement.Start();
    for (var iteration = 0; iteration < 1000; iteration++) RecordAndPlay(commands, entity, iteration);
    var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
    Assert.Equal(0L, allocated);
    // The last command of the last recording had an even sum, so it enabled the component.
    Assert.True(IsEnabled<Stunned>(world, entity));
  }

  private static void RecordAndPlay(CommandBuffer commands, Entity entity, int iteration) {
    commands.Reset();
    for (var index = 0; index < 32; index++) commands.SetEnabled<Stunned>(entity, (iteration + index) % 2 == 0);
    if (!commands.Playback().Succeeded) {
      throw new InvalidOperationException("Playback failed.");
    }
  }

  private static (bool Stunned, bool Visible) States(World world, Entity entity) {
    using var read = world.Read();
    return (read.IsEnabled<Stunned>(entity), read.IsEnabled<Visible>(entity));
  }

  private static bool IsEnabled<T>(World world, Entity entity) where T : unmanaged, IEnableableComponent {
    using var read = world.Read();
    return read.IsEnabled<T>(entity);
  }
}

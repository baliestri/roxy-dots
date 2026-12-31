// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Roxy.Entities.Commands;
using Roxy.Entities.Diagnostics;
using Roxy.Entities.Tests.Fixtures;

namespace Roxy.Entities.Tests.Commands;

public sealed class CommandLifetimeTests {
  [Fact]
  public void Empty_buffer_completes_and_releases_exclusive_access() {
    using var world = CreateRuntime().CreateWorld();
    using var commands = world.CreateCommandBuffer();
    Assert.Null(commands.LastResult);
    Assert.Equal(new PlaybackResult(0, -1, PlaybackError.None), commands.Playback());
    Assert.Equal(CommandBufferState.Completed, commands.State);
    Assert.Equal(new PlaybackResult(0, -1, PlaybackError.None), commands.LastResult);
    AssertWorldUsable(world);
  }

  [Fact]
  public void Completed_buffer_refuses_replay_and_recording_until_reset() {
    using var world = CreateRuntime().CreateWorld();
    var entity = world.Create();
    using var commands = world.CreateCommandBuffer();
    commands.Add(entity, new Health(1));
    Assert.True(commands.Playback().Succeeded);
    AssertNotRecordable(commands, entity);
    Assert.Equal(CommandBufferState.Completed, commands.State);
    commands.Reset();
    Assert.Null(commands.LastResult);
    Assert.Equal(CommandBufferState.Recording, commands.State);
    Assert.Equal(0, commands.GetStatistics().Count);
    commands.Set(entity, new Health(2));
    Assert.True(commands.Playback().Succeeded);
    using var read = world.Read();
    Assert.Equal(2, read.Get<Health>(entity).Value);
  }

  [Fact]
  public void Faulted_buffer_refuses_replay_and_recording_until_reset() {
    using var world = CreateRuntime().CreateWorld();
    var entity = world.Create();
    using var commands = world.CreateCommandBuffer();
    commands.Remove<Health>(entity);
    Assert.Equal(new PlaybackResult(0, 0, PlaybackError.ComponentAbsent), commands.Playback());
    AssertNotRecordable(commands, entity);
    Assert.Equal(CommandBufferState.Faulted, commands.State);
    AssertWorldUsable(world);
    commands.Reset();
    Assert.Null(commands.LastResult);
    commands.Add(entity, new Health(3));
    Assert.True(commands.Playback().Succeeded);
  }

  [Theory]
  [InlineData(0)]
  [InlineData(1)]
  [InlineData(2)]
  public void Conflicting_access_throws_before_playing_and_keeps_the_buffer_recordable(int scopeKind) {
    using var world = CreateRuntime().CreateWorld();
    var entity = world.Create();
    world.Add(entity, new Position(new Vector3(1)));
    var query = world.Query().Write<Position>().Prepare();
    using var commands = world.CreateCommandBuffer();
    commands.Add(entity, new Health(4));
    switch (scopeKind) {
      case 0:
      {
        using var scope = world.Read();
        AssertPreflightConflict(commands);
        break;
      }
      case 1:
      {
        using var scope = world.Write();
        AssertPreflightConflict(commands);
        break;
      }
      default:
      {
        using var scope = query.Write();
        AssertPreflightConflict(commands);
        break;
      }
    }

    using (var read = world.Read()) {
      Assert.False(read.Has<Health>(entity));
    }

    commands.Add<Player>(entity);
    Assert.Equal(new PlaybackResult(2, -1, PlaybackError.None), commands.Playback());
    using (var read = world.Read()) {
      Assert.Equal(4, read.Get<Health>(entity).Value);
      Assert.True(read.Has<Player>(entity));
    }
  }

  [Fact]
  [SuppressMessage("ReSharper", "DisposeOnUsingVariable",
    Justification = "The test disposes the World before playback; using keeps cleanup if an assertion fails.")]
  public void Disposed_world_prevents_playback_but_not_reset_or_dispose() {
    using var world = CreateRuntime().CreateWorld();
    var entity = world.Create();
    using var commands = world.CreateCommandBuffer();
    commands.Add<Player>(entity);
    world.Dispose();
    Assert.Throws<ObjectDisposedException>(() => commands.Playback());
    Assert.Equal(CommandBufferState.Recording, commands.State);
    Assert.Null(commands.LastResult);
    Assert.Equal(0L, commands.GetStatistics().TotalApplied);
    commands.Reset();
    commands.Dispose();
    Assert.Equal(CommandBufferState.Disposed, commands.State);
  }

  [Fact]
  [SuppressMessage("ReSharper", "DisposeOnUsingVariable",
    Justification = "The test disposes the buffer explicitly to check readable state; using keeps cleanup on failure.")]
  public void Disposed_buffer_rejects_playback_and_keeps_its_last_result() {
    using var world = CreateRuntime().CreateWorld();
    using var commands = world.CreateCommandBuffer();
    var completed = commands.Playback();
    commands.Dispose();
    Assert.Throws<ObjectDisposedException>(() => commands.Playback());
    Assert.Equal(completed, commands.LastResult);
    Assert.Equal(CommandBufferState.Disposed, commands.State);
    AssertWorldUsable(world);
  }

  [Fact]
  public void Resource_failure_mid_playback_keeps_the_prefix_and_the_current_entity_data() {
    var faults = new PreparationFaults();
    using var world = CreateRuntime().CreateWorld(new TrackingNativeAllocator(), faults);
    var entity = world.Create();
    world.Add(entity, new Position(new Vector3(1, 2, 3)));
    using var commands = world.CreateCommandBuffer();
    commands.Add(entity, new Health(5));
    commands.Add(entity, new Velocity(new Vector3(4)));
    commands.Destroy(entity);
    // Each Add creates a new archetype; the second creation fails inside the second command.
    faults.Arm(PreparationStage.Archetype, 2);
    var result = commands.Playback();
    Assert.Equal(new PlaybackResult(1, 1, PlaybackError.ResourceExhausted), result);
    Assert.Equal(PlaybackErrorCategory.Resources, result.Category);
    Assert.Equal(CommandBufferState.Faulted, commands.State);
    Assert.Equal(1L, commands.GetStatistics().TotalApplied);
    Assert.Equal(1L, world.ExecutedCommandCount);
    Assert.True(world.Exists(entity));
    using (var read = world.Read()) {
      Assert.Equal(new Vector3(1, 2, 3), read.Get<Position>(entity).Value);
      Assert.Equal(5, read.Get<Health>(entity).Value);
      Assert.False(read.Has<Velocity>(entity));
    }

    world.ValidateInvariants();
    world.Add(entity, new Velocity(new Vector3(4)));
    using (var read = world.Read()) {
      Assert.Equal(new Vector3(4), read.Get<Velocity>(entity).Value);
    }
  }

  [Fact]
  public void Unexpected_failure_is_recorded_rethrown_and_releases_access() {
    var runtime = CreateRuntime();
    using var world = runtime.CreateWorld();
    var entity = world.Create();
    using var commands = world.CreateCommandBuffer();
    commands.Add(entity, new Health(1));
    // A malformed record stands in for corrupted storage: it is a defect, not a semantic outcome.
    commands.Storage.Append(new CommandRecord((CommandKind)byte.MaxValue, entity,
      runtime.Components.Resolve<Health>().Id, 0, 0), []);
    commands.Storage.Append(new CommandRecord(CommandKind.Destroy, entity, default, 0, 0), []);
    Assert.Throws<ArgumentOutOfRangeException>(() => commands.Playback());
    Assert.Equal(new PlaybackResult(1, 1, PlaybackError.Unexpected), commands.LastResult);
    Assert.Equal(PlaybackErrorCategory.Unexpected, commands.LastResult.GetValueOrDefault().Category);
    Assert.Equal(CommandBufferState.Faulted, commands.State);
    Assert.Throws<InvalidOperationException>(() => commands.Playback());
    Assert.True(world.Exists(entity));
    using (var read = world.Read()) {
      Assert.Equal(1, read.Get<Health>(entity).Value);
    }

    AssertWorldUsable(world);
  }

  private static void AssertPreflightConflict(CommandBuffer commands) {
    Assert.Throws<InvalidOperationException>(() => commands.Playback());
    Assert.Equal(CommandBufferState.Recording, commands.State);
    Assert.Null(commands.LastResult);
    Assert.Equal(0L, commands.GetStatistics().TotalApplied);
  }

  private static void AssertNotRecordable(CommandBuffer commands, Entity entity) {
    Assert.Throws<InvalidOperationException>(() => commands.Playback());
    Assert.Throws<InvalidOperationException>(() => commands.Add<Player>(entity));
    Assert.Throws<InvalidOperationException>(() => commands.Set(entity, new Health(1)));
    Assert.Throws<InvalidOperationException>(() => commands.Destroy(entity));
    Assert.Throws<InvalidOperationException>(() => commands.EnsureCapacity(1, 1));
  }

  private static void AssertWorldUsable(World world) {
    using (world.Read()) { }

    var probe = world.Create();
    world.Destroy(probe);
    world.ValidateInvariants();
  }
}

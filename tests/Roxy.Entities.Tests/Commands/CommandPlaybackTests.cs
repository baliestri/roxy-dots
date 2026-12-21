// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Numerics;

namespace Roxy.Entities.Tests.Commands;

public sealed class CommandPlaybackTests {
  [Fact]
  public void Playback_stops_at_first_error_and_requires_reset() {
    using var world = CreateRuntime().CreateWorld();
    var entity = world.Create();
    using var commands = world.CreateCommandBuffer();
    commands.Add(entity, new Health(7));
    commands.Add(entity, new Health(8));
    commands.Destroy(entity);
    var result = commands.Playback();
    Assert.False(result.Succeeded);
    Assert.Equal(1, result.AppliedCount);
    Assert.Equal(1, result.FailedCommandIndex);
    Assert.Equal(PlaybackError.ComponentAlreadyPresent, result.Error);
    Assert.Equal(PlaybackErrorCategory.Semantic, result.Category);
    Assert.Equal(CommandBufferState.Faulted, commands.State);
    Assert.Equal(result, commands.LastResult.GetValueOrDefault());
    Assert.Throws<InvalidOperationException>(() => commands.Playback());
    using (var read = world.Read()) {
      Assert.Equal(7, read.Get<Health>(entity).Value);
    }

    commands.Reset();
    commands.Destroy(entity);
    Assert.True(commands.Playback().Succeeded);
    Assert.False(world.Exists(entity));
  }

  [Fact]
  public void Add_set_remove_runs_in_recorded_order() {
    using var world = CreateRuntime().CreateWorld();
    var entity = world.Create();
    var observer = world.Create();
    using var commands = world.CreateCommandBuffer();
    commands.Add(entity, new Health(1));
    commands.Set(entity, new Health(2));
    commands.Add(observer, new Health(3));
    commands.Set(observer, new Health(4));
    commands.Remove<Health>(entity);
    var result = commands.Playback();
    Assert.Equal(new PlaybackResult(5, -1, PlaybackError.None), result);
    Assert.True(result.Succeeded);
    Assert.Equal(PlaybackErrorCategory.None, result.Category);
    Assert.Equal(CommandBufferState.Completed, commands.State);
    using (var read = world.Read()) {
      Assert.False(read.Has<Health>(entity));
      Assert.Equal(4, read.Get<Health>(observer).Value);
    }

    world.ValidateInvariants();
  }

  [Fact]
  public void Remove_then_add_installs_the_new_value() {
    using var world = CreateRuntime().CreateWorld();
    var entity = world.Create();
    world.Add(entity, new Health(1));
    world.Add(entity, new Position(new Vector3(1, 2, 3)));
    using var commands = world.CreateCommandBuffer();
    commands.Remove<Health>(entity);
    commands.Add(entity, new Health(9));
    Assert.True(commands.Playback().Succeeded);
    using (var read = world.Read()) {
      Assert.Equal(9, read.Get<Health>(entity).Value);
      Assert.Equal(new Vector3(1, 2, 3), read.Get<Position>(entity).Value);
    }

    world.ValidateInvariants();
  }

  [Fact]
  public void Destroy_then_set_fails_on_the_dead_entity_after_destroying_it() {
    using var world = CreateRuntime().CreateWorld();
    var entity = world.Create();
    world.Add(entity, new Health(1));
    using var commands = world.CreateCommandBuffer();
    commands.Destroy(entity);
    commands.Set(entity, new Health(2));
    Assert.Equal(new PlaybackResult(1, 1, PlaybackError.EntityNotAlive), commands.Playback());
    Assert.False(world.Exists(entity));
    Assert.Equal(0u, world.EntityCount);
    world.ValidateInvariants();
  }

  [Fact]
  public void Stale_handle_after_recycling_never_touches_the_new_occupant() {
    using var world = CreateRuntime().CreateWorld();
    var stale = world.Create();
    using var commands = world.CreateCommandBuffer();
    commands.Set(stale, new Health(5));
    world.Destroy(stale);
    var recycled = world.Create();
    Assert.Equal(stale.Index, recycled.Index);
    world.Add(recycled, new Health(1));
    Assert.Equal(new PlaybackResult(0, 0, PlaybackError.EntityNotAlive), commands.Playback());
    using (var read = world.Read()) {
      Assert.Equal(1, read.Get<Health>(recycled).Value);
    }

    world.ValidateInvariants();
  }

  [Fact]
  public void Dead_handle_stays_recordable_and_fails_at_playback() {
    using var world = CreateRuntime().CreateWorld();
    var dead = world.Create();
    world.Destroy(dead);
    using var commands = world.CreateCommandBuffer();
    commands.Destroy(dead);
    commands.Add<Player>(dead);
    Assert.Equal(2, commands.GetStatistics().Count);
    Assert.Equal(new PlaybackResult(0, 0, PlaybackError.EntityNotAlive), commands.Playback());
  }

  [Fact]
  public void Tags_are_added_and_removed_without_payload() {
    using var world = CreateRuntime().CreateWorld();
    var entity = world.Create();
    using var commands = world.CreateCommandBuffer();
    commands.Add<Player>(entity);
    commands.Remove<Player>(entity);
    commands.Add<Player>(entity);
    Assert.Equal(new PlaybackResult(3, -1, PlaybackError.None), commands.Playback());
    Assert.Equal(0, commands.GetStatistics().PayloadBytes);
    using (var read = world.Read()) {
      Assert.True(read.Has<Player>(entity));
    }

    world.ValidateInvariants();
  }

  [Fact]
  public void Default_add_zeroes_data_without_running_the_constructor() {
    using var world = CreateRuntime().CreateWorld();
    var entity = world.Create();
    using var commands = world.CreateCommandBuffer();
    commands.Add<Constructed>(entity);
    Assert.True(commands.Playback().Succeeded);
    using var read = world.Read();
    Assert.Equal(0, read.Get<Constructed>(entity).Value);
  }

  [Fact]
  public void Set_on_an_absent_component_never_adds_it() {
    using var world = CreateRuntime().CreateWorld();
    var entity = world.Create();
    world.Add(entity, new Position(new Vector3(1)));
    var location = world.RequireLocation(entity);
    using var commands = world.CreateCommandBuffer();
    commands.Set(entity, new Health(3));
    var result = commands.Playback();
    Assert.Equal(new PlaybackResult(0, 0, PlaybackError.ComponentAbsent), result);
    Assert.Equal(PlaybackErrorCategory.Semantic, result.Category);
    Assert.Equal(location, world.RequireLocation(entity));
    using var read = world.Read();
    Assert.False(read.Has<Health>(entity));
  }

  [Fact]
  public void Component_removed_after_recording_is_reported_absent_at_playback() {
    using var world = CreateRuntime().CreateWorld();
    var entity = world.Create();
    world.Add(entity, new Health(1));
    using var commands = world.CreateCommandBuffer();
    commands.Set(entity, new Health(2));
    commands.Remove<Health>(entity);
    world.Remove<Health>(entity);
    Assert.Equal(new PlaybackResult(0, 0, PlaybackError.ComponentAbsent), commands.Playback());
    using var read = world.Read();
    Assert.False(read.Has<Health>(entity));
  }

  [Fact]
  public void Playback_applies_the_recorded_copy_not_the_later_source_value() {
    using var world = CreateRuntime().CreateWorld();
    var source = world.Create();
    var target = world.Create();
    world.Add(source, new Position(new Vector3(1, 2, 3)));
    world.Add(target, new Position(new Vector3(0)));
    using var commands = world.CreateCommandBuffer();
    var local = new Health(7);
    commands.Add(target, in local);
    local.Value = 99;
    using (var read = world.Read()) {
      commands.Set(target, in read.Get<Position>(source));
    }

    using (var write = world.Write()) {
      write.Get<Position>(source).Value = new Vector3(9);
    }

    Assert.True(commands.Playback().Succeeded);
    using (var read = world.Read()) {
      Assert.Equal(7, read.Get<Health>(target).Value);
      Assert.Equal(new Vector3(1, 2, 3), read.Get<Position>(target).Value);
      Assert.Equal(new Vector3(9), read.Get<Position>(source).Value);
    }

    world.ValidateInvariants();
  }

  [Fact]
  public void Counters_include_only_applied_commands() {
    using var world = CreateRuntime().CreateWorld();
    var entity = world.Create();
    using var commands = world.CreateCommandBuffer();
    commands.Add(entity, new Health(1));
    commands.Add<Player>(entity);
    commands.Add<Player>(entity);
    commands.Destroy(entity);
    Assert.Equal(new PlaybackResult(2, 2, PlaybackError.ComponentAlreadyPresent), commands.Playback());
    Assert.Equal(2L, commands.GetStatistics().TotalApplied);
    Assert.Equal(2L, world.ExecutedCommandCount);
    commands.Reset();
    commands.Destroy(entity);
    Assert.True(commands.Playback().Succeeded);
    Assert.Equal(3L, commands.GetStatistics().TotalApplied);
    Assert.Equal(3L, world.ExecutedCommandCount);
    Assert.Equal(5L, world.RecordedCommandCount);
  }
}

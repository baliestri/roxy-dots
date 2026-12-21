// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using static Roxy.Entities.Tests.Schedules.HandwrittenSystems;

namespace Roxy.Entities.Tests.Schedules;

/// <summary>
///   Exercises what a schedule does when a system or a playback fails. In every case there is no rollback, access
///   is released, and the schedule works again on the next run.
/// </summary>
public sealed class ScheduleFailureTests {
  [Fact]
  public void Throwing_system_stops_the_run_discards_the_group_commands_and_releases_access() {
    var log = new List<string>();
    var fail = new Toggle();
    using var world = CreateRuntime().CreateWorld();
    var survivor = world.Create();
    world.Add(survivor, new Health(0));
    using var schedule = world.Schedule()
      .Group("A", group => group
        .Add<Heal>()
        .Add(new Step((_, commands) => commands.Add(commands.Create(), new Health(100))))
        .Add(new Step((_, _) =>
        {
          if (fail.On) {
            throw new InvalidOperationException("system failure");
          }
        }))
        .Add(new Step((_, _) => log.Add("after failure"))))
      .Group("B", group => group.Add(new Step((_, _) => log.Add("next group"))))
      .Build();

    var exception = Assert.Throws<InvalidOperationException>(schedule.Run);

    Assert.Equal("system failure", exception.Message);
    Assert.Empty(log);
    // The recorded creation was discarded, not played back, while the earlier write stays.
    Assert.Equal(1u, world.EntityCount);
    Assert.Equal(0, world.GetStatistics().CommandsExecuted);
    using (var read = world.Read()) {
      Assert.Equal(1, read.Get<Health>(survivor).Value);
    }

    // Access was released, and the next run starts from clean buffers.
    world.Destroy(world.Create());
    fail.On = false;
    schedule.Run();
    Assert.Equal(["after failure", "next group"], log);
    Assert.Equal(2u, world.EntityCount);
    Assert.Equal(2, world.GetStatistics().CommandsExecuted);
  }

  [Fact]
  public void Failed_playback_throws_with_the_group_and_result_and_keeps_the_applied_prefix() {
    var log = new List<string>();
    var conflict = new Toggle();
    using var world = CreateRuntime().CreateWorld();
    var entity = world.Create();
    using var schedule = world.Schedule()
      .Group("A", group => group.Add(new Step((_, commands) =>
      {
        commands.Add(entity, new Health(1));
        if (conflict.On) {
          commands.Add(entity, new Health(2));
        }

        commands.Remove<Health>(entity);
      })))
      .Group("B", group => group.Add(new Step((_, _) => log.Add("next group"))))
      .Build();

    var exception = Assert.Throws<SchedulePlaybackException>(schedule.Run);

    Assert.Equal("A", exception.Group);
    Assert.Equal(new PlaybackResult(1, 1, PlaybackError.ComponentAlreadyPresent), exception.Result);
    Assert.Contains("'A'", exception.Message, StringComparison.Ordinal);
    Assert.Contains(nameof(PlaybackError.ComponentAlreadyPresent), exception.Message, StringComparison.Ordinal);
    Assert.Empty(log);
    // No rollback: the first Add stays applied.
    using (var read = world.Read()) {
      Assert.Equal(1, read.Get<Health>(entity).Value);
    }

    world.Remove<Health>(entity);
    conflict.On = false;
    schedule.Run();
    Assert.Equal(["next group"], log);
    using var check = world.Read();
    Assert.False(check.Has<Health>(entity));
  }

  [Fact]
  public void Misuse_while_recording_is_the_systems_own_failure_and_the_next_run_starts_clean() {
    using var world = CreateRuntime().CreateWorld();
    using var other = CreateRuntime().CreateWorld();
    var foreign = other.Create();
    var misuse = new Toggle();
    using var schedule = world.Schedule()
      .Group("A", group => group.Add(new Step((_, commands) =>
      {
        if (misuse.On) {
          // Recording validates the World of the entity, so the misuse surfaces as the system's own exception.
          commands.Destroy(foreign);
        }
      })))
      .Build();
    Assert.Throws<ArgumentException>(schedule.Run);
    misuse.On = false;
    schedule.Run();
    Assert.True(other.Exists(foreign));
  }

  [Fact]
  public void Running_one_group_fails_and_recovers_like_running_all() {
    var fail = new Toggle();
    using var world = CreateRuntime().CreateWorld();
    using var schedule = world.Schedule()
      .Group("A", group => group.Add(new Step((_, commands) =>
      {
        commands.Create();
        if (fail.On) {
          throw new NotSupportedException("group failure");
        }
      })))
      .Build();
    Assert.Throws<NotSupportedException>(() => schedule.Run("A"));
    Assert.Equal(0u, world.EntityCount);
    fail.On = false;
    schedule.Run("A");
    Assert.Equal(1u, world.EntityCount);
  }

  /// <summary>A failure a test turns off between two runs of the same schedule.</summary>
  private sealed class Toggle {
    internal bool On { get; set; } = true;
  }
}

// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Commands;
using static Roxy.Entities.Tests.Fixtures.CleanupComponents;
using static Roxy.Entities.Tests.Fixtures.CloneComponents;
using static Roxy.Entities.Tests.Fixtures.ReferenceComponents;
using static Roxy.Entities.Tests.Fixtures.TestBuffers;

namespace Roxy.Entities.Tests.Cloning;

/// <summary>Clones recorded in a command buffer.</summary>
public sealed class CloneCommandTests {
  [Fact]
  public void Recording_one_is_one_command_that_reads_nothing() {
    using var fixture = new CloneWorld();
    var source = fixture.CreateFull(1);
    using var commands = fixture.World.CreateCommandBuffer();
    // Systems record while they hold access.
    using (fixture.World.Write()) {
      commands.Clone(source);
    }

    var statistics = commands.GetStatistics();
    Assert.Equal(1, statistics.Count);
    Assert.Equal(0, statistics.PayloadBytes);
    Assert.Equal(1u, fixture.World.EntityCount);
  }

  [Fact]
  public void The_source_is_read_when_its_command_is_applied() {
    using var fixture = new CloneWorld();
    var world = fixture.World;
    var source = fixture.Create(static (target, entity) => target.Add(entity, new Health(1)));
    using var commands = world.CreateCommandBuffer();
    var first = commands.Clone(source);
    commands.Set(source, new Health(2));
    commands.Add<Player>(source);
    var second = commands.Clone(source);
    commands.Remove<Player>(source);
    commands.Destroy(source);
    using (var write = world.Write()) {
      write.Set(source, new Health(9));
    }

    Assert.Equal(new PlaybackResult(6, -1, PlaybackError.None), commands.Playback());

    Assert.False(world.Exists(source));
    Assert.Equal(9, fixture.Get<Health>(commands.Resolve(first)).Value);
    Assert.False(fixture.Has<Player>(commands.Resolve(first)));
    Assert.Equal(2, fixture.Get<Health>(commands.Resolve(second)).Value);
    Assert.True(fixture.Has<Player>(commands.Resolve(second)));
  }

  [Fact]
  public void Later_commands_change_the_copy_and_not_the_source() {
    using var fixture = new CloneWorld();
    var world = fixture.World;
    var source = fixture.CreateFull(1);
    var expected = fixture.Describe(source);
    using var commands = world.CreateCommandBuffer();
    var copy = commands.Clone(source);
    // The value would be joined to a creation, and must not be joined to a clone.
    commands.Add(copy, new Pair(source, 1, commands.Reference(copy)));
    commands.Set(copy, new Health(70));
    commands.AppendToBuffer(copy, new Item(-1));
    commands.Remove<Player>(copy);
    var gone = commands.Clone(source);
    commands.Destroy(gone);

    Assert.Equal(new PlaybackResult(7, -1, PlaybackError.None), commands.Playback());

    var entity = commands.Resolve(copy);
    Assert.Equal(expected, fixture.Describe(source));
    Assert.Equal(new Pair(source, 1, entity), fixture.Get<Pair>(entity));
    Assert.Equal(70, fixture.Get<Health>(entity).Value);
    Assert.Equal([.. Items(INLINE_ITEMS + 3, 1), new Item(-1)], fixture.GetBuffer<Item>(entity));
    Assert.False(fixture.Has<Player>(entity));
    Assert.False(world.Exists(commands.Resolve(gone)));
    Assert.Equal(2u, world.EntityCount);
  }

  [Fact]
  public void A_component_the_copy_already_has_fails_at_its_own_command() {
    using var fixture = new CloneWorld();
    var source = fixture.Create(static (target, entity) => target.Add(entity, new Health(1)));
    using var commands = fixture.World.CreateCommandBuffer();
    var copy = commands.Clone(source);
    commands.Add(copy, new Health(2));
    Assert.Equal(new PlaybackResult(1, 1, PlaybackError.ComponentAlreadyPresent), commands.Playback());
    Assert.Equal(1, fixture.Get<Health>(commands.Resolve(copy)).Value);
  }

  [Fact]
  public void Other_values_can_refer_to_the_copy() {
    using var fixture = new CloneWorld();
    var world = fixture.World;
    var turret = fixture.Create(static (target, entity) => target.Add(entity, new Health(5)));
    var tank = world.Create();
    world.Add(tank, new Tank(turret, 1));
    using var commands = world.CreateCommandBuffer();
    commands.Create();
    var copy = commands.Clone(tank);
    var squad = commands.Create();
    commands.AddBuffer(squad, [new Seat(0, commands.Reference(copy)), new Seat(1, tank)]);
    Assert.True(commands.Playback().Succeeded);
    var entity = commands.Resolve(copy);
    Assert.Equal([new Seat(0, entity), new Seat(1, tank)], fixture.GetBuffer<Seat>(commands.Resolve(squad)));
    // The other members are reached through the copy.
    var copied = fixture.Get<Tank>(entity).Turret;
    Assert.NotEqual(turret, copied);
    Assert.Equal(5, fixture.Get<Health>(copied).Value);
  }

  [Fact]
  public void An_entity_of_the_same_recording_can_be_cloned() {
    using var fixture = new CloneWorld();
    using var commands = fixture.World.CreateCommandBuffer();
    commands.Create();
    var turret = commands.Create();
    commands.Add(turret, new Health(4));
    var tank = commands.Create();
    commands.Add(tank, new Tank(commands.Reference(turret), 1));
    commands.Add(tank, new Pair(commands.Reference(tank), 2, commands.Reference(turret)));
    var copy = commands.Clone(tank);
    commands.Set(tank, new Pair(default, 3, default));
    var second = commands.Clone(copy);

    Assert.Equal(new PlaybackResult(9, -1, PlaybackError.None), commands.Playback());

    var seen = new HashSet<Entity>();
    foreach (var deferred in new[] { tank, copy, second }) {
      var entity = commands.Resolve(deferred);
      var linked = fixture.Get<Tank>(entity).Turret;
      Assert.True(seen.Add(entity));
      Assert.True(seen.Add(linked));
      Assert.Equal(4, fixture.Get<Health>(linked).Value);
      var expected = deferred.Equals(tank) ? new Pair(default, 3, default) : new Pair(entity, 2, linked);
      Assert.Equal(expected, fixture.Get<Pair>(entity));
    }

    Assert.Equal(7u, fixture.World.EntityCount);
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void A_source_that_is_not_alive_stops_the_playback(bool awaits) {
    using var fixture = new CloneWorld();
    var world = fixture.World;
    var other = fixture.Create(static (target, entity) => target.Add(entity, new Health(1)));
    var source = fixture.Create(static (target, entity) => target.Add(entity, new Health(2)));
    if (awaits) {
      world.Add(source, new Body(1));
    }

    using var commands = world.CreateCommandBuffer();
    var first = commands.Clone(other);
    commands.Destroy(source);
    var failed = commands.Clone(source);
    var never = commands.Clone(other);

    Assert.Equal(new PlaybackResult(2, 2, PlaybackError.EntityNotAlive), commands.Playback());

    Assert.Equal(2u, world.EntityCount);
    Assert.Equal(1, fixture.Get<Health>(commands.Resolve(first)).Value);
    Assert.False(commands.TryResolve(failed, out var _));
    Assert.False(commands.TryResolve(never, out var _));
    commands.Reset();
    var again = commands.Clone(other);
    Assert.True(commands.Playback().Succeeded);
    Assert.True(world.Exists(commands.Resolve(again)));
  }

  [Fact]
  public void A_deferred_source_that_was_destroyed_is_not_alive() {
    using var fixture = new CloneWorld();
    using var commands = fixture.World.CreateCommandBuffer();
    var source = commands.Create();
    commands.Destroy(source);
    commands.Clone(source);
    Assert.Equal(new PlaybackResult(2, 2, PlaybackError.EntityNotAlive), commands.Playback());
    Assert.Equal(0u, fixture.World.EntityCount);
  }

  [Fact]
  public void Sources_are_validated_when_they_are_recorded() {
    using var fixture = new CloneWorld();
    using var foreign = new CloneWorld();
    using var commands = fixture.World.CreateCommandBuffer();
    using var other = fixture.World.CreateCommandBuffer();
    var earlier = commands.Create();
    commands.Reset();
    var deferred = commands.Create();
    Assert.Throws<InvalidOperationException>(() => commands.Clone(default(Entity)));
    Assert.Throws<InvalidOperationException>(() => commands.Clone(default(DeferredEntity)));
    Assert.Throws<ArgumentException>(() => commands.Clone(foreign.World.Create()));
    Assert.Throws<ArgumentException>(() => commands.Clone(commands.Reference(deferred)));
    Assert.Throws<ArgumentException>(() => commands.Clone(other.Create()));
    Assert.Throws<InvalidOperationException>(() => commands.Clone(earlier));
    Assert.Equal(1, commands.GetStatistics().Count);
    var copy = commands.Clone(deferred);
    Assert.True(commands.Playback().Succeeded);
    Assert.True(fixture.World.Exists(commands.Resolve(copy)));
    Assert.Throws<InvalidOperationException>(() => commands.Clone(fixture.World.Create()));
  }

  [Fact]
  public void Each_clone_counts_as_one_command() {
    using var fixture = new CloneWorld();
    var world = fixture.World;
    var tank = world.Create();
    world.AddBuffer(tank, [new Wheel(world.Create()), new Wheel(world.Create())]);
    using var commands = world.CreateCommandBuffer(4);
    commands.Clone(tank);
    commands.Clone(tank);
    var (recorded, executed) = (world.RecordedCommandCount, world.ExecutedCommandCount);
    Assert.Equal(2, recorded);
    Assert.True(commands.Playback().Succeeded);
    Assert.Equal(2, commands.GetStatistics().TotalApplied);
    Assert.Equal(executed + 2, world.ExecutedCommandCount);
    Assert.Equal(9u, world.EntityCount);
  }

  [Fact]
  public void A_recorded_clone_has_the_position_of_its_copy_and_no_payload() {
    using var fixture = new CloneWorld();
    var source = fixture.World.Create();
    using var commands = fixture.World.CreateCommandBuffer();
    commands.Create();
    commands.Clone(source);
    var record = commands.Storage.GetRecord(1);
    Assert.Equal((CommandKind.Clone, source, 2, 0),
      (record.Kind, record.Entity, record.Deferred, record.PayloadLength));
  }
}

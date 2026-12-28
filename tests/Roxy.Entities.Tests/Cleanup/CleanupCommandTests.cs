// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using Roxy.Entities.Diagnostics;
using Roxy.Entities.Tests.Fixtures;
using static Roxy.Entities.Tests.Fixtures.CleanupComponents;
using static Roxy.Entities.Tests.Fixtures.TestBuffers;

namespace Roxy.Entities.Tests.Cleanup;

[SuppressMessage("ReSharper", "AccessToDisposedClosure",
  Justification = "Every delegate runs before the method that creates it returns and disposes what it captures.")]
public sealed class CleanupCommandTests {
  [Fact]
  public void A_recorded_destruction_keeps_the_cleanup_components_until_they_are_removed() {
    using var world = CreateCleanupRuntime().CreateWorld();
    var entity = Create(world);
    using var commands = world.CreateCommandBuffer();

    commands.Destroy(entity);
    commands.Set(entity, new Body(8));
    commands.AppendToBuffer(entity, new Voice(3));
    Assert.Equal(new PlaybackResult(3, -1, PlaybackError.None), commands.Playback());

    Assert.False(world.Exists(entity));
    Assert.True(world.IsAwaitingCleanup(entity));
    using (var read = world.Read()) {
      Assert.Equal(new Body(8), read.Get<Body>(entity));
      Assert.Equal(Voices(4), read.GetBuffer<Voice>(entity).AsReadOnlySpan());
      Assert.False(read.Has<Health>(entity));
    }

    world.ValidateInvariants();
    commands.Reset();
    commands.SetBuffer(entity, Voices(1));
    commands.Remove<Voice>(entity);
    commands.Remove<Body>(entity);
    Assert.True(commands.Playback().Succeeded);
    Assert.False(world.IsAwaitingCleanup(entity));
    Assert.Equal(0, world.GetStatistics().ChunkCount);
    world.ValidateInvariants();
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void An_entity_created_and_destroyed_by_one_buffer_awaits_cleanup(bool apart) {
    using var world = CreateCleanupRuntime().CreateWorld();
    using var commands = world.CreateCommandBuffer();
    var created = commands.Create();
    if (apart) {
      // Anything between them keeps the components from joining the creation.
      commands.Destroy(commands.Create());
    }

    commands.Add(created, new Health(1));
    commands.Add(created, new Body(7));
    commands.Destroy(created);
    commands.Set(created, new Body(9));

    Assert.True(commands.Playback().Succeeded);

    var entity = commands.Resolve(created);
    Assert.True(world.IsAwaitingCleanup(entity));
    using (var read = world.Read()) {
      Assert.Equal(new Body(9), read.Get<Body>(entity));
    }

    Assert.Equal(0u, world.EntityCount);
    world.ValidateInvariants();
  }

  [Fact]
  public void Everything_else_fails_as_for_a_dead_entity_and_changes_nothing() {
    using var world = CreateCleanupRuntime().CreateWorld();
    var entity = Create(world);
    world.Destroy(entity);
    world.Remove<Voice>(entity);

    AssertDead(world, commands => commands.Destroy(entity));
    AssertDead(world, commands => commands.Add<Player>(entity));
    AssertDead(world, commands => commands.Add(entity, new Health(1)));
    AssertDead(world, commands => commands.Add(entity, new Body(1)));
    AssertDead(world, commands => commands.AddBuffer(entity, Items(1)));
    AssertDead(world, commands => commands.AddBuffer(entity, Voices(1)));
    AssertDead(world, commands => commands.Set(entity, new Health(1)));
    AssertDead(world, commands => commands.Set(entity, new Sound(1)));
    AssertDead(world, commands => commands.Remove<Health>(entity));
    AssertDead(world, commands => commands.Remove<Sound>(entity));
    AssertDead(world, commands => commands.SetBuffer(entity, Voices(1)));
    AssertDead(world, commands => commands.AppendToBuffer(entity, new Item(1)));
    AssertDead(world, commands => commands.SetEnabled<EnableableComponents.Stunned>(entity, true));

    using var read = world.Read();
    Assert.Equal(new Body(7), read.Get<Body>(entity));
  }

  [Fact]
  public void A_living_entity_keeps_its_errors() {
    using var world = CreateCleanupRuntime().CreateWorld();
    var entity = Create(world);
    using var commands = world.CreateCommandBuffer();

    commands.Add(entity, new Body(1));
    Assert.Equal(PlaybackError.ComponentAlreadyPresent, commands.Playback().Error);
    commands.Reset();
    commands.Remove<Sound>(entity);
    Assert.Equal(PlaybackError.ComponentAbsent, commands.Playback().Error);
  }

  [Fact]
  public void The_tag_is_refused_when_it_is_recorded() {
    using var world = CreateCleanupRuntime().CreateWorld();
    var entity = Create(world);
    using var commands = world.CreateCommandBuffer();
    var created = commands.Create();

    Assert.Throws<InvalidOperationException>(() => commands.Add<AwaitingCleanup>(entity));
    Assert.Throws<InvalidOperationException>(() => commands.Add<AwaitingCleanup>(created));
    Assert.Throws<InvalidOperationException>(() => commands.Remove<AwaitingCleanup>(entity));
    Assert.Throws<InvalidOperationException>(() => commands.Remove<AwaitingCleanup>(created));

    Assert.Equal(1, commands.GetStatistics().Count);
  }

  [Fact]
  public void Memory_that_runs_out_leaves_the_entity_alive() {
    var allocator = new TrackingNativeAllocator();
    var faults = new PreparationFaults();
    using var world = CreateCleanupRuntime().CreateWorld(allocator, faults);
    var entity = Create(world);
    using var commands = world.CreateCommandBuffer();
    commands.Set(entity, new Health(2));
    commands.Destroy(entity);

    allocator.FailNextAllocation();
    Assert.Equal(new PlaybackResult(1, 1, PlaybackError.ResourceExhausted), commands.Playback());

    Assert.True(world.Exists(entity));
    using (var read = world.Read()) {
      Assert.Equal(2, read.Get<Health>(entity).Value);
      Assert.Equal(Voices(3), read.GetBuffer<Voice>(entity).AsReadOnlySpan());
    }

    world.ValidateInvariants();
  }

  private static Entity Create(World world) {
    var entity = world.Create();
    world.Add(entity, new Body(7));
    world.Add(entity, new Health(3));
    world.AddBuffer(entity, Voices(3));
    return entity;
  }

  private static void AssertDead(World world, Action<CommandBuffer> record) {
    using var commands = world.CreateCommandBuffer();
    record(commands);
    Assert.Equal(new PlaybackResult(0, 0, PlaybackError.EntityNotAlive), commands.Playback());
    world.ValidateInvariants();
  }
}

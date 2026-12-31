// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Numerics;
using static Roxy.Entities.Tests.Fixtures.CleanupComponents;
using static Roxy.Entities.Tests.Fixtures.EnableableComponents;
using static Roxy.Entities.Tests.Fixtures.TestBuffers;

namespace Roxy.Entities.Tests.Cloning;

/// <summary>What the copy of one entity has, by both ways to create it.</summary>
public sealed class CloneContentTests {
  /// <summary>Lengths inside the chunk, exactly full, and outside it, for each kind of enabled state.</summary>
  public static TheoryData<int, int, bool> Contents {
    get
    {
      var data = new TheoryData<int, int, bool>();
      foreach (var number in new[] { 0, 1, 2, 3 }) {
        foreach (var items in new[] { 0, 1, INLINE_ITEMS, INLINE_ITEMS + 1, 40 }) {
          data.Add(number, items, false);
          data.Add(number, items, true);
        }
      }

      return data;
    }
  }

  public static TheoryData<bool> Ways => [false, true];

  [Theory]
  [MemberData(nameof(Contents))]
  public void A_copy_has_everything_its_source_has(int number, int items, bool recorded) {
    using var fixture = new CloneWorld();
    fixture.CreateFull(100);
    var source = fixture.CreateFull(number, items);
    fixture.CreateFull(200);
    var expected = fixture.Describe(source);
    Assert.Equal(9, expected.Count);

    var copy = Clone(fixture, source, recorded);

    Assert.NotEqual(source, copy);
    Assert.True(fixture.World.Exists(copy));
    Assert.Equal(4u, fixture.World.EntityCount);
    Assert.Equal(expected, fixture.Describe(copy));
    Assert.Equal(expected, fixture.Describe(source));
  }

  [Theory]
  [InlineData(false, false)]
  [InlineData(false, true)]
  [InlineData(true, false)]
  [InlineData(true, true)]
  public void Changing_either_one_leaves_the_other_alone(bool changesSource, bool recorded) {
    using var fixture = new CloneWorld();
    var source = fixture.CreateFull(2);
    var expected = fixture.Describe(source);
    var copy = Clone(fixture, source, recorded);
    var (changed, other) = changesSource ? (source, copy) : (copy, source);

    using (var write = fixture.World.Write()) {
      write.Set(changed, new Health(-1));
      write.Set(changed, new Position(new Vector3(9)));
      write.SetEnabled<Stunned>(changed, false);
      write.SetEnabled<Visible>(changed, true);
      write.GetBuffer<Outside>(changed)[0] = new Outside(-7);
      write.GetBuffer<Link>(changed).Add(new Link(other));
      var items = write.GetBuffer<Item>(changed);
      items.AddRange(Items(50));
      items[0] = new Item(-9);
    }

    Assert.Equal(expected, fixture.Describe(other));
    using (var write = fixture.World.Write()) {
      write.GetBuffer<Item>(changed).Clear();
      write.GetBuffer<Item>(changed).TrimExcess();
    }

    fixture.World.Remove<Outside>(changed);
    fixture.World.ValidateInvariants();
    Assert.Equal(expected, fixture.Describe(other));
    fixture.World.Destroy(changed);
    Assert.Equal(expected, fixture.Describe(other));
  }

  [Theory]
  [MemberData(nameof(Ways))]
  public void Destroying_either_one_frees_only_its_own_buffers(bool recorded) {
    using var fixture = new CloneWorld();
    var source = fixture.CreateFull(1);
    var expected = fixture.Describe(source);
    var blocks = fixture.Allocator.ActiveBlocks;
    var copy = Clone(fixture, source, recorded);
    Assert.Equal(blocks + 2, fixture.Allocator.ActiveBlocks);
    fixture.World.Destroy(source);
    Assert.Equal(blocks, fixture.Allocator.ActiveBlocks);
    Assert.Equal(expected, fixture.Describe(copy));
  }

  [Theory]
  [MemberData(nameof(Ways))]
  public void Spare_room_is_not_copied(bool recorded) {
    using var fixture = new CloneWorld();
    var source = fixture.Create(static (world, entity) => world.AddBuffer(entity, Items(100)));
    using (var write = fixture.World.Write()) {
      write.GetBuffer<Item>(source).Resize(INLINE_ITEMS + 1);
    }

    var before = fixture.World.GetStatistics();
    var copy = Clone(fixture, source, recorded);
    var after = fixture.World.GetStatistics();
    Assert.Equal(before.BufferBlockCount + 1, after.BufferBlockCount);
    Assert.Equal(before.BufferBytes + (INLINE_ITEMS + 1) * sizeof(int), after.BufferBytes);
    Assert.Equal(Items(INLINE_ITEMS + 1), fixture.GetBuffer<Item>(copy));
  }

  [Theory]
  [InlineData(0, false)]
  [InlineData(1, false)]
  [InlineData(INLINE_ITEMS, false)]
  [InlineData(INLINE_ITEMS, true)]
  public void Elements_that_fit_again_go_back_into_the_row(int left, bool recorded) {
    using var fixture = new CloneWorld();
    var source = fixture.Create(static (world, entity) => world.AddBuffer(entity, Items(100)));
    using (var write = fixture.World.Write()) {
      write.GetBuffer<Item>(source).Resize(left);
    }

    var before = fixture.World.GetStatistics();
    var copy = Clone(fixture, source, recorded);
    var after = fixture.World.GetStatistics();
    Assert.Equal(before.BufferBlockCount, after.BufferBlockCount);
    Assert.Equal(Items(left), fixture.GetBuffer<Item>(copy));
    using (var write = fixture.World.Write()) {
      write.GetBuffer<Item>(copy).AddRange(Items(20, 500));
    }

    Assert.Equal(Items(left), fixture.GetBuffer<Item>(source));
  }

  [Theory]
  [MemberData(nameof(Ways))]
  public void Cleanup_components_are_not_copied(bool recorded) {
    using var fixture = new CloneWorld();
    var source = fixture.CreateFull(3);
    fixture.World.Add(source, new Body(7));
    fixture.World.Add<Tracked>(source);
    fixture.World.AddBuffer(source, Voices(INLINE_VOICES + 2));
    var expected = fixture.Describe(source);

    var copy = Clone(fixture, source, recorded);

    Assert.Equal(12, expected.Count);
    Assert.Equal(expected, fixture.Describe(source));
    Assert.Equal(fixture.Describe(source, true), fixture.Describe(copy));
    Assert.Equal(9, fixture.Describe(copy).Count);
    // Nothing is left to clean up.
    fixture.World.Destroy(copy);
    Assert.False(fixture.World.IsAwaitingCleanup(copy));
  }

  [Theory]
  [MemberData(nameof(Ways))]
  public void An_entity_with_nothing_to_copy_gives_one_without_components(bool recorded) {
    using var fixture = new CloneWorld();
    var bare = fixture.World.Create();
    var body = fixture.Create(static (world, entity) => world.Add(entity, new Body(7)),
      static (world, entity) => world.AddBuffer(entity, Voices(9)));
    foreach (var source in new[] { bare, body }) {
      var copy = Clone(fixture, source, recorded);
      Assert.True(fixture.World.Exists(copy));
      Assert.Empty(fixture.Describe(copy));
      Assert.Equal(fixture.World.RequireLocation(bare).ChunkId, fixture.World.RequireLocation(copy).ChunkId);
    }

    Assert.Equal(4u, fixture.World.EntityCount);
  }

  [Theory]
  [MemberData(nameof(Ways))]
  public void A_copy_can_be_cloned_like_any_other_entity(bool recorded) {
    using var fixture = new CloneWorld();
    var source = fixture.CreateFull(2);
    var expected = fixture.Describe(source);
    var last = source;
    for (var index = 0; index < 5; index++) last = Clone(fixture, last, recorded);
    Assert.Equal(expected, fixture.Describe(last));
    Assert.Equal(6u, fixture.World.EntityCount);
  }

  [Theory]
  [MemberData(nameof(Ways))]
  public void Clones_fill_their_chunks_and_go_on_in_others(bool recorded) {
    using var fixture = new CloneWorld();
    var source = fixture.CreateFull(1, INLINE_ITEMS);
    var expected = fixture.Describe(source);
    var copies = new List<Entity>();
    for (var index = 0; index < 200; index++) copies.Add(Clone(fixture, source, recorded));
    Assert.True(fixture.World.GetStatistics().ChunkCount > 2);
    foreach (var copy in copies) Assert.Equal(expected, fixture.Describe(copy));
    Assert.Equal(200, copies.Distinct().Count());
  }

  [Fact]
  public void The_chunk_that_receives_the_copy_counts_as_changed() {
    using var fixture = new CloneWorld();
    var world = fixture.World;
    var plain = fixture.Create(static (target, entity) => target.Add(entity, new Health(1)));
    var physical = fixture.Create(static (target, entity) => target.Add(entity, new Health(2)),
      static (target, entity) => target.Add(entity, new Body(2)));
    var changed = world.Query().Read<Health>().Changed<Health>().Prepare();
    Assert.Equal(2, changed.Count());
    using (var scope = changed.Read()) {
      foreach (var _ in scope) { }
    }

    Assert.Equal(0, changed.Count());

    // It goes to the archetype of the plain one, whose chunk has both. The chunk of the source stays as it was.
    var copy = world.Clone(physical);
    Assert.Equal(world.RequireLocation(plain).ChunkId, world.RequireLocation(copy).ChunkId);
    Assert.Equal(2, changed.Count());
  }

  [Fact]
  public void Queries_see_the_copy() {
    using var fixture = new CloneWorld();
    var world = fixture.World;
    var before = world.Query().All<Health>().None<Body>().Prepare();
    var source = fixture.Create(static (target, entity) => target.Add(entity, new Health(1)),
      static (target, entity) => target.Add(entity, new Body(2)));
    Assert.Equal(0, before.Count());
    world.Clone(source);
    Assert.Equal(1, before.Count());
    Assert.Equal(1, world.Query().All<Body>().Prepare().Count());
  }

  [Fact]
  public void Handles_are_validated_like_the_ones_of_other_changes() {
    using var fixture = new CloneWorld();
    using var other = new CloneWorld();
    var world = fixture.World;
    var foreign = other.World.Create();
    var dead = world.Create();
    world.Destroy(dead);
    var awaiting = fixture.Create(static (target, entity) => target.Add(entity, new Body(1)));
    world.Destroy(awaiting);

    foreach (var clone in new Action<Entity>[] {
               entity => world.Clone(entity), entity => world.CloneMany(entity, 3).Dispose(),
               entity => world.CloneMany(entity, 0).Dispose()
             }) {
      Assert.Equal("Entity handle is invalid.", Assert.Throws<InvalidOperationException>(() => clone(default)).Message);
      Assert.Throws<ArgumentException>(() => clone(foreign));
      Assert.Equal("Entity is not alive.", Assert.Throws<InvalidOperationException>(() => clone(dead)).Message);
      Assert.Equal("Entity is not alive.", Assert.Throws<InvalidOperationException>(() => clone(awaiting)).Message);
    }

    Assert.Equal(0u, world.EntityCount);
    Assert.True(world.IsAwaitingCleanup(awaiting));
  }

  [Fact]
  public void It_fails_while_any_access_is_active_and_after_the_World_is_disposed() {
    var fixture = new CloneWorld();
    var world = fixture.World;
    var source = fixture.CreateFull(1);
    using (world.Read()) {
      Assert.Throws<InvalidOperationException>(() => world.Clone(source));
      Assert.Throws<InvalidOperationException>(() => world.CloneMany(source, 2).Dispose());
    }

    using (world.CloneMany(source, 2)) {
      Assert.Throws<InvalidOperationException>(() => world.Clone(source));
    }

    Assert.Equal(3u, world.EntityCount);
    world.Clone(source);
    fixture.Dispose();
    Assert.Throws<ObjectDisposedException>(() => world.Clone(source));
    Assert.Throws<ObjectDisposedException>(() => world.CloneMany(source, 2).Dispose());
  }

  private static Entity Clone(CloneWorld fixture, Entity source, bool recorded) {
    if (!recorded) {
      return fixture.World.Clone(source);
    }

    using var commands = fixture.World.CreateCommandBuffer();
    var copy = commands.Clone(source);
    Assert.Equal(new PlaybackResult(1, -1, PlaybackError.None), commands.Playback());
    return commands.Resolve(copy);
  }
}

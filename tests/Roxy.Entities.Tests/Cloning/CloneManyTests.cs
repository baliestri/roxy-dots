// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using static Roxy.Entities.Tests.Fixtures.CleanupComponents;
using static Roxy.Entities.Tests.Fixtures.CloneComponents;
using static Roxy.Entities.Tests.Fixtures.EnableableComponents;
using static Roxy.Entities.Tests.Fixtures.ReferenceComponents;
using static Roxy.Entities.Tests.Fixtures.TestBuffers;

namespace Roxy.Entities.Tests.Cloning;

/// <summary>Many copies at once, and the scope that shows them.</summary>
public sealed class CloneManyTests {
  /// <summary>None, few, and enough to fill the chunk of the source and several more.</summary>
  public static TheoryData<int> Counts => [0, 1, 7, 8, 9, 500];

  [Theory]
  [MemberData(nameof(Counts))]
  public void Every_copy_has_everything_the_source_has(int count) {
    using var fixture = new CloneWorld();
    for (var index = 0; index < 5; index++) fixture.CreateFull(index);
    var source = fixture.CreateFull(4);
    fixture.World.Add(source, new Body(4));
    var expected = fixture.Describe(source, true);

    var copies = CloneMany(fixture, source, count);

    Assert.Equal(count, copies.Distinct().Count());
    Assert.Equal((uint)(6 + count), fixture.World.EntityCount);
    foreach (var copy in copies) Assert.Equal(expected, fixture.Describe(copy));
    Assert.Equal(6u, (uint)fixture.World.Query().All<Reading>().Prepare().Count() - (uint)count);
  }

  [Theory]
  [MemberData(nameof(Counts))]
  public void Each_group_refers_to_itself(int count) {
    using var fixture = new CloneWorld();
    var world = fixture.World;
    var outsider = world.Create();
    // The members share their archetype, so the copies of all of them are next to each other.
    var members = new Entity[4];
    for (var index = 0; index < members.Length; index++) members[index] = world.Create();
    for (var index = 0; index < members.Length; index++) {
      world.Add(members[index], new Tank(index == 0 ? members[1] : default, index));
      world.Add(members[index], new Pair(members[0], index, outsider));
      world.AddBuffer(members[index], [new Seat(index, members[index])]);
      Wheel[] wheels = index == 0 ? [new Wheel(members[1]), new Wheel(members[2]), new Wheel(members[3])] : [];
      world.AddBuffer(members[index], wheels);
    }

    var roots = CloneMany(fixture, members[0], count);

    Assert.Equal(count, roots.Count);
    Assert.Equal((uint)(5 + 4 * count), world.EntityCount);
    var seen = new HashSet<Entity>(members);
    foreach (var root in roots) {
      var wheels = fixture.GetBuffer<Wheel>(root);
      Entity[] group = [root, .. wheels.Select(static wheel => wheel.Value)];
      Assert.Equal(new Tank(group[1], 0), fixture.Get<Tank>(root));
      for (var index = 0; index < group.Length; index++) {
        Assert.True(seen.Add(group[index]));
        Assert.Equal(new Pair(root, index, outsider), fixture.Get<Pair>(group[index]));
        Assert.Equal([new Seat(index, group[index])], fixture.GetBuffer<Seat>(group[index]));
      }
    }
  }

  [Fact]
  public void The_scope_shows_only_the_copies_of_the_source_and_changes_them() {
    using var fixture = new CloneWorld();
    var world = fixture.World;
    // Another member goes to the same archetype, before and after the ones of the source.
    var wheel = fixture.CreateFull(8);
    world.AddBuffer<Wheel>(wheel, []);
    var source = fixture.CreateFull(6);
    world.AddBuffer(source, [new Wheel(wheel)]);
    var expected = fixture.Describe(source);
    var expectedWheel = fixture.Describe(wheel);

    var roots = new List<Entity>();
    using (var scope = world.CloneMany(source, 300)) {
      foreach (var chunk in scope) {
        var health = chunk.Write<Health>();
        var items = chunk.WriteBuffers<Item>();
        Assert.Equal(chunk.Count, health.Length);
        Assert.Equal(chunk.Count, chunk.Entities.Length);
        for (var row = 0; row < health.Length; row++) {
          Assert.Equal(6, health[row].Value);
          Assert.Equal(INLINE_ITEMS + 3, items[row].Length);
          health[row] = new Health(1000 + roots.Count);
          items[row].Add(new Item(roots.Count));
          roots.Add(chunk.Entities[row]);
        }
      }
    }

    Assert.Equal(300, roots.Distinct().Count());
    Assert.Equal(expected, fixture.Describe(source));
    Assert.Equal(expectedWheel, fixture.Describe(wheel));
    for (var index = 0; index < roots.Count; index++) {
      Assert.Equal(1000 + index, fixture.Get<Health>(roots[index]).Value);
      Assert.Equal([.. Items(INLINE_ITEMS + 3, 6), new Item(index)], fixture.GetBuffer<Item>(roots[index]));
      var copied = Assert.Single(fixture.GetBuffer<Wheel>(roots[index])).Value;
      Assert.Equal(expectedWheel, fixture.Describe(copied));
    }
  }

  [Fact]
  public void The_scope_refuses_what_the_copies_do_not_have() {
    using var fixture = new CloneWorld();
    var world = fixture.World;
    var source = fixture.Create(static (target, entity) => target.Add(entity, new Health(1)),
      static (target, entity) => target.Add(entity, new Body(1)),
      static (target, entity) => target.Add<Player>(entity),
      static (target, entity) => target.AddBuffer(entity, Voices(1)),
      static (target, entity) => target.AddBuffer(entity, Items(1)));
    using var scope = world.CloneMany(source, 2);
    var chunks = 0;
    foreach (var chunk in scope) {
      chunks++;
      Assert.Equal("The new entities do not have the component.", Message(chunk, static rows => rows.Write<Body>()));
      Assert.Equal("The new entities do not have the component.",
        Message(chunk, static rows => rows.Write<Position>()));
      Assert.Equal("The new entities do not have the component.",
        Message(chunk, static rows => rows.WriteBuffers<Voice>()));
      Assert.Equal("Tags have no data storage.", Message(chunk, static rows => rows.Write<Player>()));
      Assert.Equal("The component is a buffer, not one value; use the members for buffers.",
        Message(chunk, static rows => rows.Write<Item>()));
      Assert.Equal(1, chunk.Write<Health>()[0].Value);
    }

    Assert.Equal(1, chunks);
  }

  [Fact]
  public void Enabled_states_of_copies_do_not_touch_their_neighbors() {
    using var fixture = new CloneWorld();
    var world = fixture.World;
    var enabled = fixture.Create(static (target, entity) => target.Add(entity, new Stunned(1)),
      static (target, entity) => target.Add<Visible>(entity));
    var disabled = world.Clone(enabled);
    fixture.SetEnabled<Stunned>(disabled, false);
    fixture.SetEnabled<Visible>(disabled, false);
    var expected = new List<(Entity Entity, bool IsEnabled)> { (enabled, true), (disabled, false) };
    foreach (var count in new[] { 3, 1, 8, 13, 21, 2, 700, 5 })
      foreach (var (source, isEnabled) in new[] { (enabled, true), (disabled, false) })
        foreach (var copy in CloneMany(fixture, source, count))
          expected.Add((copy, isEnabled));

    using var read = world.Read();
    foreach (var (entity, isEnabled) in expected) {
      Assert.Equal(isEnabled, read.IsEnabled<Stunned>(entity));
      Assert.Equal(isEnabled, read.IsEnabled<Visible>(entity));
    }
  }

  [Fact]
  public void Outside_buffers_of_the_copies_are_separate() {
    using var fixture = new CloneWorld();
    var source = fixture.Create(static (target, entity) => target.AddBuffer(entity, Items(30)));
    var blocks = fixture.Allocator.ActiveBlocks;
    var copies = CloneMany(fixture, source, 20);
    Assert.Equal(blocks + 20, fixture.Allocator.ActiveBlocks);
    foreach (var copy in copies) {
      using (var write = fixture.World.Write()) {
        write.GetBuffer<Item>(copy)[0] = new Item(-1);
      }

      foreach (var other in copies.Append(source))
        Assert.Equal(other == copy ? -1 : 0, fixture.GetBuffer<Item>(other)[0].Value);
      using (var write = fixture.World.Write()) {
        write.GetBuffer<Item>(copy)[0] = new Item(0);
      }
    }

    foreach (var copy in copies) fixture.World.Destroy(copy);
    Assert.Equal(Items(30), fixture.GetBuffer<Item>(source));
  }

  [Fact]
  public void A_negative_count_is_refused() {
    using var fixture = new CloneWorld();
    var source = fixture.World.Create();
    Assert.Throws<ArgumentOutOfRangeException>(() => fixture.World.CloneMany(source, -1).Dispose());
    fixture.World.Clone(source);
    Assert.Equal(2u, fixture.World.EntityCount);
  }

  private static List<Entity> CloneMany(CloneWorld fixture, Entity source, int count) {
    var copies = new List<Entity>();
    using var scope = fixture.World.CloneMany(source, count);
    foreach (var chunk in scope) copies.AddRange(chunk.Entities);
    return copies;
  }

  private static string Message(BlueprintChunk chunk, ChunkAccess access) {
    try {
      access(chunk);
    }
    catch (InvalidOperationException exception) {
      return exception.Message;
    }

    return "";
  }

  private delegate void ChunkAccess(BlueprintChunk chunk);
}

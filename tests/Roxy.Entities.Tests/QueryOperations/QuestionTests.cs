// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using Roxy.Entities.Tests.Fixtures;
using static Roxy.Entities.Tests.Fixtures.CleanupComponents;
using static Roxy.Entities.Tests.Fixtures.EnableableComponents;
using static Roxy.Entities.Tests.QueryOperations.OperationWorld;

namespace Roxy.Entities.Tests.QueryOperations;

/// <summary><c>Count</c>, <c>IsEmpty</c>, and <c>Single</c> against a traversal of the same query.</summary>
[SuppressMessage("ReSharper", "AccessToDisposedClosure",
  Justification = "Every delegate runs before the method that creates it returns and disposes what it captures.")]
public sealed class QuestionTests {
  public static TheoryData<string, int> Selections {
    get
    {
      var data = new TheoryData<string, int>();
      foreach (var name in OperationQueries.Names) {
        foreach (var count in new[] { 0, 1, 40, 3000 }) data.Add(name, count);
      }

      return data;
    }
  }

  [Theory]
  [MemberData(nameof(Selections))]
  public void Questions_agree_with_a_traversal(string name, int count) {
    // Three seeds, so that small Worlds are not all alike.
    for (var seed = 1; seed <= 3; seed++) {
      using var fixture = new OperationWorld(count, seed);
      var before = OperationQueries.Prepare(fixture.World, name);
      AssertAgree(before);
      var more = fixture.Fill(3, static (world, entity, index) =>
      {
        world.Add(entity, new Health(index));
        world.Add(entity, new Stunned(index));
      });
      AssertAgree(before);
      AssertAgree(OperationQueries.Prepare(fixture.World, name));
      fixture.World.Destroy(more[1]);
      AssertAgree(before);
    }
  }

  // 1,000 rows of an entity with one small component and a bit cover several words of a bit column, and an end in the
  // middle of one.
  [Theory]
  [InlineData(1)]
  [InlineData(7)]
  [InlineData(8)]
  [InlineData(63)]
  [InlineData(64)]
  [InlineData(65)]
  [InlineData(701)]
  [InlineData(1500)]
  public void Counting_follows_the_enabled_state(int count) {
    using var fixture = new OperationWorld();
    var entities = fixture.Fill(count, static (world, entity, index) => world.Add(entity, new Stunned(index)));
    var enabled = fixture.World.Query().All<Stunned>().Prepare();
    var disabled = fixture.World.Query().None<Stunned>().Prepare();
    Assert.Equal((count, 0), (enabled.Count(), disabled.Count()));

    for (var index = 0; index < count; index += 3) fixture.SetEnabled<Stunned>(entities[index], false);
    var expected = (count + 2) / 3;
    Assert.Equal((count - expected, expected), (enabled.Count(), disabled.Count()));

    foreach (var entity in entities) fixture.SetEnabled<Stunned>(entity, false);
    Assert.Equal((0, count), (enabled.Count(), disabled.Count()));
    Assert.True(enabled.IsEmpty());
    Assert.False(disabled.IsEmpty());

    // The bits of the rows that are gone stay in the chunk, and are not counted.
    foreach (var entity in entities) fixture.SetEnabled<Stunned>(entity, true);
    for (var index = 1; index < count; index++) fixture.World.Destroy(entities[index]);
    Assert.Equal((1, 0), (enabled.Count(), disabled.Count()));
  }

  [Fact]
  public void Single_returns_the_only_selected_entity() {
    using var fixture = new OperationWorld();
    var world = fixture.World;
    var stunned = world.Query().All<Stunned>().Prepare();
    var players = world.Query().All<Player>().Prepare();
    var entities = fixture.Fill(900, static (world, entity, index) => world.Add(entity, new Stunned(index)));
    foreach (var entity in entities) fixture.SetEnabled<Stunned>(entity, false);
    world.Add<Player>(entities[600]);
    Assert.Equal(entities[600], players.Single());
    foreach (var entity in new[] { entities[0], entities[600], entities[899] }) {
      fixture.SetEnabled<Stunned>(entity, true);
      Assert.Equal(entity, stunned.Single());
      fixture.SetEnabled<Stunned>(entity, false);
    }
  }

  [Fact]
  public void Single_fails_when_there_is_none() {
    using var fixture = new OperationWorld();
    var world = fixture.World;
    var query = world.Query().All<Stunned>().Prepare();
    AssertNone();
    var entity = fixture.Fill(1, static (world, entity, _) => world.Add(entity, new Stunned(1)))[0];
    fixture.SetEnabled<Stunned>(entity, false);
    AssertNone();
    world.Destroy(entity);
    AssertNone();

    void AssertNone() {
      Assert.Equal("The query selects no entity.",
        Assert.Throws<InvalidOperationException>(() => query.Single()).Message);
    }
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void Single_fails_when_there_are_several(bool apart) {
    using var fixture = new OperationWorld();
    var query = fixture.World.Query().All<Stunned>().Prepare();
    var entities = fixture.Fill(2, (world, entity, index) =>
    {
      world.Add(entity, new Stunned(index));
      if (apart && index == 1) {
        world.Add<Player>(entity);
      }
    });
    Assert.Equal("The query selects more than one entity.",
      Assert.Throws<InvalidOperationException>(() => query.Single()).Message);

    fixture.SetEnabled<Stunned>(entities[0], false);
    Assert.Equal(entities[1], query.Single());
  }

  [Fact]
  public void Single_may_return_an_entity_that_awaits_cleanup() {
    using var fixture = new OperationWorld();
    var world = fixture.World;
    var entity = fixture.Fill(1, static (world, entity, _) => world.Add(entity, new Body(3)))[0];
    var bodies = world.Query().All<Body>().Prepare();
    var living = world.Query().All<Body>().None<AwaitingCleanup>().Prepare();
    world.Destroy(entity);
    Assert.Equal(entity, bodies.Single());
    Assert.Equal((1, 0), (bodies.Count(), living.Count()));
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void Asking_does_not_advance_a_change_filter(bool writes) {
    using var fixture = new OperationWorld();
    var world = fixture.World;
    var entities = fixture.Fill(2000, static (world, entity, index) => world.Add(entity, new Health(index)));
    var query = writes
      ? world.Query().Write<Health>().Changed<Health>().Prepare()
      : world.Query().Read<Health>().Changed<Health>().Prepare();

    // Asked before the first traversal, everything is new, and stays so.
    Ask(query, 2000);
    Ask(query, 2000);
    Assert.Equal(2000, Traverse(query, writes).Count);
    Ask(query, 0);

    using (var write = world.Write()) {
      write.Set(entities[0], new Health(-1));
    }

    var changed = query.Count();
    Assert.InRange(changed, 1, 1999);
    Ask(query, changed);
    Assert.Equal(changed, Traverse(query, writes).Count);
    Ask(query, 0);
    Assert.Throws<InvalidOperationException>(() => query.Single());
  }

  [Fact]
  public void Asking_is_never_a_change() {
    using var fixture = new OperationWorld();
    var world = fixture.World;
    fixture.Fill(10, static (world, entity, index) => world.Add(entity, new Health(index)));
    var watcher = world.Query().Read<Health>().Changed<Health>().Prepare();
    var writer = world.Query().Write<Health>().Prepare();
    Assert.Equal(10, Traverse(watcher).Count);
    var version = world.ChangeVersion;
    Ask(writer, 10);
    Assert.Equal(version, world.ChangeVersion);
    Assert.Empty(Traverse(watcher));
  }

  [Fact]
  public void Questions_allocate_no_managed_memory() {
    using var fixture = new OperationWorld(3000);
    PreparedQuery[] queries = [
      .. OperationQueries.Names.Select(name => OperationQueries.Prepare(fixture.World, name))
    ];
    var only = fixture.World.Query().All<Sound>().Prepare();
    fixture.Fill(1, static (world, entity, _) => world.Add(entity, new Sound(1)));
    var expected = AskAll(queries, only);
    var agreed = 0;

    var before = AllocationMeasurement.Start();
    for (var iteration = 0; iteration < 8; iteration++) agreed += AskAll(queries, only) == expected ? 1 : 0;
    var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

    Assert.Equal(0L, allocated);
    Assert.Equal(8, agreed);
  }

  private static long AskAll(PreparedQuery[] queries, PreparedQuery only) {
    long total = only.Single().Generation;
    foreach (var query in queries) total += query.Count() + (query.IsEmpty() ? 1 : 0);
    return total;
  }

  private static void Ask(PreparedQuery query, int expected) {
    Assert.Equal(expected, query.Count());
    Assert.Equal(expected == 0, query.IsEmpty());
  }

  private static void AssertAgree(PreparedQuery query) {
    var (count, isEmpty) = (query.Count(), query.IsEmpty());
    var single = count == 1 ? query.Single() : default;
    var failure = count == 1 ? null : Record.Exception(() => query.Single());
    // Traversed last, because that is what advances a change filter.
    var selected = Traverse(query);
    Assert.Equal((selected.Count, selected.Count == 0), (count, isEmpty));
    if (selected.Count == 1) {
      Assert.Equal(selected[0], single);
    }
    else {
      Assert.IsType<InvalidOperationException>(failure);
    }
  }
}

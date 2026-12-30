// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Runtime.InteropServices;
using Roxy.Entities.Storage;
using Roxy.Entities.Tests.Fixtures;
using static Roxy.Entities.Tests.Fixtures.CleanupComponents;
using static Roxy.Entities.Tests.Fixtures.EnableableComponents;
using static Roxy.Entities.Tests.Fixtures.TestBuffers;
using static Roxy.Entities.Tests.QueryOperations.OperationWorld;

namespace Roxy.Entities.Tests.QueryOperations;

/// <summary>Changes through a query against the same change made entity by entity in a World with the same history.</summary>
[SuppressMessage("ReSharper", "AccessToDisposedClosure",
  Justification = "Every delegate runs before the method that creates it returns and disposes what it captures.")]
public sealed class QueryChangeTests {
  private const string ALL = "all";
  private const string NONE_LEFT = "all but one";

  public static TheoryData<string, string, bool, int> Changes {
    get
    {
      var data = new TheoryData<string, string, bool, int>();
      using var world = CreateOperationRuntime().CreateWorld();
      foreach (var selection in OperationQueries.Names) {
        foreach (var change in OperationChange.Names) {
          data.Add(selection, change, false, 40);
          // Some filters contradict each other, and there is no such query.
          if (Record.Exception(() => OperationChange.Prepare(world, selection, change, true)) is null) {
            data.Add(selection, change, true, 200);
          }
        }
      }

      return data;
    }
  }

  public static TheoryData<string, int, string> Shapes {
    get
    {
      var data = new TheoryData<string, int, string>();
      foreach (var shape in new[] { ALL, "one", NONE_LEFT, "first", "last", "alternating", "runs", "two chunks" }) {
        foreach (var waiting in new[] { 0, 5, -1 }) {
          foreach (var change in new[] {
                     "Destroy", "Add tag", "Add Position", "Add outside buffer", "Remove Health",
                     "Remove cleanup buffer"
                   }) data.Add(shape, waiting, change);
        }
      }

      return data;
    }
  }

  [Theory]
  [MemberData(nameof(Changes))]
  public void A_change_gives_the_result_of_a_loop(string selection, string name, bool guarded, int count) {
    using var byQuery = new OperationWorld(count, count);
    using var byEntity = new OperationWorld(count, count);
    var query = OperationChange.Prepare(byQuery.World, selection, name, guarded);
    var change = OperationChange.Get(name);
    var selected = Traverse(OperationChange.Prepare(byEntity.World, selection, name, guarded));
    var before = byQuery.Capture();

    if (change.TryApply(byEntity.World, selected)) {
      change.ByQuery(byQuery.World, query);
      AssertSame(byEntity, byQuery);
    }
    else {
      Assert.Throws<InvalidOperationException>(() => change.ByQuery(byQuery.World, query));
      byQuery.AssertCaptured(before);
      byQuery.World.ValidateInvariants();
    }
  }

  [Theory]
  [MemberData(nameof(Shapes))]
  public void Any_part_of_a_chunk_can_be_selected(string shape, int waiting, string name) {
    using var byQuery = new OperationWorld();
    using var byEntity = new OperationWorld();
    var change = OperationChange.Get(name);
    Shape(byEntity);
    Shape(byQuery);
    var selected = Traverse(byEntity.World.Query().All<Stunned>().Prepare());
    Assert.NotEmpty(selected);
    Assert.True(change.TryApply(byEntity.World, selected));

    change.ByQuery(byQuery.World, byQuery.World.Query().All<Stunned>().Prepare());

    AssertSame(byEntity, byQuery);

    void Shape(OperationWorld fixture) {
      var capacity = FindCapacity();
      // Rows that are in the destination already, so that runs start anywhere in it: none, a few, or as many as leave
      // the room of what is selected in one chunk.
      var count = string.Equals(shape, "two chunks", StringComparison.Ordinal) ? 2 * capacity + 3 : capacity;
      var ready = waiting >= 0 ? waiting : capacity / 2;
      var others = fixture.Fill(ready, static (world, entity, index) => Give(world, entity, index));
      foreach (var entity in others) change.ByEntity(fixture.World, entity);
      var entities = fixture.Fill(count, static (world, entity, index) => Give(world, entity, index));
      foreach (var entity in others.Where(fixture.World.Exists)) fixture.SetEnabled<Stunned>(entity, false);
      for (var index = 0; index < count; index++) {
        fixture.SetEnabled<Stunned>(entities[index], IsSelected(shape, index, count));
        fixture.SetEnabled<Visible>(entities[index], index % 3 == 0 || index % 7 == 1);
      }
    }
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void An_entity_that_moved_is_not_visited_again(bool preparedLast) {
    using var fixture = new OperationWorld();
    var world = fixture.World;
    var early = world.Query().All<Health>().Prepare();
    fixture.Fill(3000, static (world, entity, index) => world.Add(entity, new Health(index)));
    if (preparedLast) {
      // The destination exists already, and is one of the archetypes of the query.
      var first = fixture.Fill(1, static (world, entity, _) => world.Add(entity, new Health(-1)))[0];
      world.Add<Player>(first);
      world.Remove<Player>(first);
    }

    var query = preparedLast ? world.Query().All<Health>().Prepare() : early;
    var count = query.Count();
    world.Add<Player>(query);
    Assert.Equal((count, count), (query.Count(), world.Query().All<Health>().All<Player>().Prepare().Count()));
    Assert.Throws<InvalidOperationException>(() => world.Add<Player>(query));
    world.Remove<Player>(query);
    Assert.Equal((count, 0), (query.Count(), world.Query().All<Player>().Prepare().Count()));
    world.ValidateInvariants();
  }

  [Fact]
  public void Several_archetypes_can_wait_for_cleanup_in_one() {
    using var byQuery = new OperationWorld();
    using var byEntity = new OperationWorld();
    foreach (var fixture in new[] { byQuery, byEntity })
      fixture.Fill(2500, static (world, entity, index) =>
      {
        if (index % 5 != 0) {
          world.Add(entity, new Body(index));
        }

        if (index % 2 == 0) {
          world.Add(entity, new Health(index));
        }

        if (index % 3 == 0) {
          world.Add(entity, new Position(new Vector3(index)));
        }
      });

    foreach (var entity in byEntity.Entities) byEntity.World.Destroy(entity);
    byQuery.World.Destroy(byQuery.World.Query().Prepare());

    AssertSame(byEntity, byQuery);
    var statistics = byQuery.World.GetStatistics();
    Assert.Equal((0u, 2000u), (statistics.EntityCount, statistics.AwaitingCleanupCount));
    // Filled one after the other, not one group of chunks per source.
    Assert.Equal(byEntity.World.GetStatistics().ChunkCount, statistics.ChunkCount);

    // The last component of an entity that waits frees it, and its slot is used again.
    byQuery.World.Remove<Body>(byQuery.World.Query().All<Body>().Prepare());
    Assert.Equal((0u, 0u, 0),
      (byQuery.World.EntityCount, byQuery.World.GetStatistics().AwaitingCleanupCount,
        byQuery.World.GetStatistics().ChunkCount));
    byQuery.World.ValidateInvariants();
    byQuery.Fill(2500, static (_, _, _) => { });
    Assert.Equal(2500u, byQuery.World.GetStatistics().AllocatedSlots);
    Assert.All(byQuery.Entities.Take(2500), entity => Assert.False(byQuery.World.Exists(entity)));
  }

  [Theory]
  [InlineData(2)]
  [InlineData(9)]
  public void Elements_may_come_from_an_entity_that_moves(int length) {
    using var fixture = new OperationWorld();
    var world = fixture.World;
    var entities = fixture.Fill(2400, (target, entity, index) =>
    {
      target.AddBuffer(entity, Voices(length));
      switch (index % 3) {
        case 1: target.Add<Player>(entity); break;
        case 2: target.Add(entity, new Stunned(index)); break;
      }
    });
    var query = world.Query().All<Voice>().Prepare();
    // The first chunk of the first archetype is given back before the others are filled, and what it held is overwritten.
    foreach (var donor in entities[..3]) {
      // The span outlives its scope on purpose: its memory still belongs to the World.
      ReadOnlySpan<Voice> voices;
      using (var read = world.Read()) {
        voices = read.GetBuffer<Voice>(donor).AsReadOnlySpan();
      }

      world.AddBuffer(query, MemoryMarshal.Cast<Voice, Item>(voices));

      using (var read = world.Read()) {
        foreach (var entity in entities) Assert.Equal(Items(length), read.GetBuffer<Item>(entity).AsReadOnlySpan());
      }

      world.Remove<Item>(query);
    }

    world.ValidateInvariants();
  }

  [Fact]
  public void Buffers_that_stay_move_and_the_others_are_freed_once() {
    using var fixture = new OperationWorld();
    var world = fixture.World;
    var entities = fixture.Fill(900, static (world, entity, index) =>
    {
      world.AddBuffer(entity, Items(index % 9, index));
      world.AddBuffer(entity, Voices(index % 5));
    });
    var outsideItems = Enumerable.Range(0, 900).Count(static index => index % 9 > INLINE_ITEMS);
    var outsideVoices = Enumerable.Range(0, 900).Count(static index => index % 5 > INLINE_VOICES);
    Assert.Equal(outsideItems + outsideVoices, world.GetStatistics().BufferBlockCount);
    var query = world.Query().All<Voice>().Prepare();
    var calls = fixture.Allocator.AllocateCalls;

    world.Add<Player>(query);
    Assert.Equal(outsideItems + outsideVoices, world.GetStatistics().BufferBlockCount);
    // Only chunks were allocated: a buffer that moves is not copied.
    Assert.InRange(fixture.Allocator.AllocateCalls - calls, 1, 20);
    AssertItems(world, entities);

    world.Destroy(query);
    Assert.Equal(outsideVoices, world.GetStatistics().BufferBlockCount);
    world.ValidateInvariants();
    world.Remove<Voice>(query);
    Assert.Equal(0, fixture.Allocator.ActiveBlocks);
  }

  [Fact]
  public void Only_the_chunks_that_receive_entities_look_changed() {
    using var fixture = new OperationWorld();
    var world = fixture.World;
    var entities = fixture.Fill(20, static (world, entity, index) =>
    {
      world.Add(entity, new Health(index));
      world.Add(entity, new Stunned(index));
    });
    fixture.SetEnabled<Stunned>(entities[3], false);
    var watcher = world.Query().Read<Health>().Changed<Health>().Prepare();
    Assert.Equal(20, Traverse(watcher).Count);

    world.Add<Player>(world.Query().All<Stunned>().Prepare());

    Assert.Equal(19, watcher.Count());
    Assert.DoesNotContain(entities[3], Traverse(watcher));
    var version = world.ChangeVersion;
    Assert.Equal((version, version),
      (world.GetColumnVersion<Health>(entities[0]), world.GetColumnVersion<Stunned>(entities[0])));
  }

  [Fact]
  public void A_change_counts_as_a_traversal_only_when_it_succeeds() {
    using var fixture = new OperationWorld();
    var world = fixture.World;
    var entities = fixture.Fill(2000, static (world, entity, index) => world.Add(entity, new Health(index)));
    var query = world.Query().Changed<Health>().Prepare();
    Assert.Equal(2000, Traverse(query).Count);
    Assert.Equal(0, query.Count());
    // Nothing changed, so nothing is selected.
    world.Destroy(query);
    Assert.Equal(2000u, world.EntityCount);

    using (var write = world.Write()) {
      write.Set(entities[0], new Health(-1));
    }

    var changed = query.Count();
    Assert.InRange(changed, 1, 1999);
    Assert.Throws<InvalidOperationException>(() => world.Add<Health>(query));
    Assert.Equal(changed, query.Count());

    world.Add<Player>(query);
    // The entities arrived in new chunks, but the query does not see what it did itself.
    Assert.Equal(0, query.Count());
    Assert.Equal(changed, world.Query().All<Player>().Prepare().Count());

    // One that selected nothing counts too.
    world.Remove<Player>(query);
    Assert.Equal(changed, world.Query().All<Player>().Prepare().Count());
  }

  [Fact]
  public void Disabled_components_decide_who_changes_and_not_what_an_entity_has() {
    using var fixture = new OperationWorld();
    var world = fixture.World;
    var entities = fixture.Fill(3, static (world, entity, index) =>
    {
      if (index != 0) {
        world.Add(entity, new Stunned(index));
      }
    });
    fixture.SetEnabled<Stunned>(entities[2], false);
    var without = world.Query().None<Stunned>().Prepare();
    Assert.Equal(2, without.Count());
    // The third has the component, though the query selects it for not being stunned.
    Assert.Equal("The query selects entities that already have 'Stunned'.",
      Assert.Throws<InvalidOperationException>(() => world.Add(without, new Stunned(9))).Message);
    Assert.Equal([null, 1f, 2f], fixture.Capture().Select(static state => state.Stunned));

    world.Remove<Stunned>(world.Query().All<Stunned>().Prepare());
    Assert.Equal([null, null, 2f], fixture.Capture().Select(static state => state.Stunned));
  }

  [Fact]
  public void Changes_into_chunks_with_room_allocate_no_managed_memory() {
    using var fixture = new OperationWorld();
    var world = fixture.World;
    fixture.Fill(100, static (world, entity, index) =>
    {
      world.Add(entity, new Health(index));
      world.Add(entity, new Stunned(index));
    });
    // One entity stays behind and one is always there: a chunk that empties is freed, and a new one takes managed memory.
    var kept = fixture.Fill(3, static (world, entity, index) =>
    {
      world.Add(entity, new Health(index));
      world.Add(entity, new Stunned(index));
    });
    world.Add<Player>(kept[1]);
    world.AddBuffer(kept[2], Items(1));
    foreach (var entity in kept) fixture.SetEnabled<Stunned>(entity, false);
    var query = world.Query().All<Stunned>().Prepare();
    Cycle();
    Cycle();

    var before = AllocationMeasurement.Start();
    for (var iteration = 0; iteration < 8; iteration++) Cycle();
    var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

    Assert.Equal(0L, allocated);
    world.ValidateInvariants();

    void Cycle() {
      world.Add<Player>(query);
      world.Remove<Player>(query);
      ReadOnlySpan<Item> elements = [new(1), new(2), new(3), new(4), new(5), new(6)];
      world.AddBuffer(query, elements);
      world.Remove<Item>(query);
    }
  }

  private static void AssertSame(OperationWorld expected, OperationWorld actual) {
    actual.World.ValidateInvariants();
    actual.AssertCaptured(expected.Capture());
    var (loop, query) = (expected.World.GetStatistics(), actual.World.GetStatistics());
    Assert.Equal((loop.EntityCount, loop.AwaitingCleanupCount, loop.BufferBlockCount, loop.BufferBytes),
      (query.EntityCount, query.AwaitingCleanupCount, query.BufferBlockCount, query.BufferBytes));
  }

  private static void AssertItems(World world, Entity[] entities) {
    using var read = world.Read();
    for (var index = 0; index < entities.Length; index++)
      Assert.Equal(Items(index % 9, index), read.GetBuffer<Item>(entities[index]).AsReadOnlySpan());
  }

  private static void Give(World world, Entity entity, int index) {
    world.Add(entity, new Health(index));
    world.Add(entity, new Stunned(index));
    world.Add<Visible>(entity);
    world.AddBuffer(entity, Voices(index % 5));
  }

  // Of the archetype that Give makes.
  private static int FindCapacity() {
    var components = CreateOperationRuntime().Components;
    return ChunkLayout.Create([
      components.Resolve<Health>(), components.Resolve<Stunned>(), components.Resolve<Visible>(),
      components.Resolve<Voice>()
    ]).Capacity;
  }

  private static bool IsSelected(string shape, int index, int count)
    => shape switch {
      ALL => true,
      "one" => index == count / 2,
      NONE_LEFT => index != count / 3,
      "first" => index == 0,
      "last" => index == count - 1,
      "alternating" => index % 2 == 0,
      "runs" => index % 23 < 11,
      "two chunks" => index != 2,
      var _ => throw new ArgumentOutOfRangeException(nameof(shape), shape, "Unknown shape.")
    };
}

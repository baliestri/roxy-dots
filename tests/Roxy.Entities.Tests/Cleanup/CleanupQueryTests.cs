// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Numerics;
using static Roxy.Entities.Tests.Fixtures.CleanupComponents;

namespace Roxy.Entities.Tests.Cleanup;

public sealed class CleanupQueryTests {
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void A_query_selects_destroyed_entities_only_when_it_asks_for_what_they_have(bool preparedFirst) {
    using var world = CreateCleanupRuntime().CreateWorld();
    var queries = preparedFirst ? Prepare(world) : null;
    var alive = Create(world, 1);
    var bare = world.Create();
    world.Add(bare, new Body(2));
    var destroyed = Create(world, 3);
    var empty = world.Create();
    world.Destroy(destroyed);
    queries ??= Prepare(world);

    Assert.Equal([alive, bare, destroyed], Select(queries["Read"]));
    Assert.Equal([alive, bare, destroyed], Select(queries["Any"]));
    Assert.Equal([destroyed], Select(queries["Awaiting"]));
    Assert.Equal([destroyed], Select(queries["AnyAwaiting"]));
    Assert.Equal([alive, bare], Select(queries["Living"]));
    // It lost the component that always comes with the body, as a destroyed entity did.
    Assert.Equal([bare, destroyed], Select(queries["Orphans"]));
    Assert.Equal([alive], Select(queries["Position"]));

    // These require nothing, so they stand for the living entities.
    Assert.Equal([alive, bare, empty], Select(queries["Everything"]));
    Assert.Equal([bare, empty], Select(queries["NoneOnly"]));
    Assert.Equal([alive, bare, empty], Select(queries["OptionalOnly"]));
    Assert.Equal([alive, bare, empty], Select(queries["LookupOnly"]));
    world.ValidateInvariants();
  }

  [Fact]
  public void Destroying_counts_as_a_change_of_what_is_left() {
    using var world = CreateCleanupRuntime().CreateWorld();
    var entity = Create(world, 1);
    var changed = world.Query().Changed<Body>().Prepare();
    Assert.Equal([entity], Select(changed));
    Assert.Empty(Select(changed));

    world.Destroy(entity);

    Assert.Equal([entity], Select(changed));
    Assert.Empty(Select(changed));
  }

  [Fact]
  public void A_traversal_reads_the_values_that_are_left() {
    using var world = CreateCleanupRuntime().CreateWorld();
    for (var index = 0; index < 3000; index++) world.Destroy(Create(world, index));

    long sum = 0;
    using (var scope = world.Query().All<AwaitingCleanup>().Read<Body>().Prepare().Read()) {
      foreach (var chunk in scope)
        foreach (ref readonly var body in chunk.Read<Body>())
          sum += body.Handle;
    }

    Assert.Equal(3000L * 2999 / 2, sum);
  }

  private static Dictionary<string, PreparedQuery> Prepare(World world)
    => new(StringComparer.Ordinal) {
      ["Read"] = world.Query().Read<Body>().Prepare(),
      ["Any"] = world.Query().Any<Body>().Any<Position>().Prepare(),
      ["Awaiting"] = world.Query().All<AwaitingCleanup>().Read<Body>().Prepare(),
      ["AnyAwaiting"] = world.Query().Any<AwaitingCleanup>().Prepare(),
      ["Living"] = world.Query().Read<Body>().None<AwaitingCleanup>().Prepare(),
      ["Orphans"] = world.Query().Read<Body>().None<Position>().Prepare(),
      ["Position"] = world.Query().Read<Position>().OptionalRead<Body>().Prepare(),
      ["Everything"] = world.Query().Prepare(),
      ["NoneOnly"] = world.Query().None<Position>().Prepare(),
      ["OptionalOnly"] = world.Query().OptionalRead<Body>().Prepare(),
      ["LookupOnly"] = world.Query().ReadLookup<Body>().Prepare()
    };

  private static Entity Create(World world, int handle) {
    var entity = world.Create();
    world.Add(entity, new Position(new Vector3(handle)));
    world.Add(entity, new Body(handle));
    return entity;
  }

  private static Entity[] Select(PreparedQuery query) {
    var entities = new List<Entity>();
    using (var scope = query.Read()) {
      foreach (var chunk in scope) entities.AddRange(chunk.Entities);
    }

    return [.. entities.OrderBy(static entity => entity.Index)];
  }
}

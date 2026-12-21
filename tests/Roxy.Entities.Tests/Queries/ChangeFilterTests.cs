// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Numerics;
using Roxy.Entities.Tests.Fixtures;

namespace Roxy.Entities.Tests.Queries;

/// <summary>
///   Exercises queries that only deliver the chunks in which a component was written since their own last
///   traversal.
/// </summary>
public sealed class ChangeFilterTests {
  private const int MANY = 3000;

  [Fact]
  public void First_traversal_sees_everything_and_the_next_sees_only_what_was_written_since() {
    using var world = CreateRuntime().CreateWorld();
    var entities = CreateHealthy(world, MANY);
    var chunks = world.GetStatistics().ChunkCount;
    Assert.True(chunks > 2);
    var query = world.Query().Read<Health>().Changed<Health>().Prepare();
    Assert.Equal((chunks, MANY), Count(query));
    Assert.Equal((0, 0), Count(query));
    using (var write = world.Write()) {
      write.Set(entities[^1], new Health(-1));
    }

    var (changedChunks, changedRows) = Count(query);
    Assert.Equal(1, changedChunks);
    // The whole chunk of the written entity is delivered, not the entity alone.
    Assert.InRange(changedRows, 1, MANY - 1);
    Assert.Equal((0, 0), Count(query));
  }

  [Fact]
  public void A_query_does_not_see_the_writes_of_its_own_traversal() {
    using var world = CreateRuntime().CreateWorld();
    CreateHealthy(world, 10);
    var query = world.Query().Write<Health>().Changed<Health>().Prepare();
    var visited = 0;
    using (var scope = query.Write()) {
      foreach (var chunk in scope) {
        visited += chunk.Count;
        foreach (ref var health in chunk.Write<Health>()) health.Value++;
      }
    }

    Assert.Equal(10, visited);
    using (var scope = query.Write()) {
      foreach (var chunk in scope) Assert.Fail($"A chunk of {chunk.Count} rows was delivered again.");
    }

    // A write by someone else, after that traversal began, is seen.
    var other = world.Query().Write<Health>().Prepare();
    using (var scope = other.Write()) {
      foreach (var chunk in scope) chunk.Write<Health>();
    }

    using (var scope = query.Write()) {
      visited = 0;
      foreach (var chunk in scope) visited += chunk.Count;
    }

    Assert.Equal(10, visited);
  }

  [Fact]
  public void An_interrupted_traversal_counts_as_done() {
    using var world = CreateRuntime().CreateWorld();
    CreateHealthy(world, MANY);
    var query = world.Query().Read<Health>().Changed<Health>().Prepare();
    Assert.Throws<NotSupportedException>(() =>
    {
      using var scope = query.Read();
      foreach (var chunk in scope) {
        Assert.True(chunk.Count > 0);
        throw new NotSupportedException("interrupted");
      }
    });
    // The chunks the interrupted traversal never reached are not delivered later either.
    Assert.Equal((0, 0), Count(query));
  }

  [Fact]
  public void Each_prepared_query_remembers_its_own_last_traversal() {
    using var world = CreateRuntime().CreateWorld();
    CreateHealthy(world, 4);
    // Two queries with identical definitions still keep separate memories.
    var first = world.Query().Read<Health>().Changed<Health>().Prepare();
    var second = world.Query().Read<Health>().Changed<Health>().Prepare();
    Assert.Equal((1, 4), Count(first));
    Assert.Equal((0, 0), Count(first));
    Assert.Equal((1, 4), Count(second));
    Assert.Equal((0, 0), Count(second));
  }

  [Fact]
  public void Filter_requires_the_component_and_only_watches_the_filtered_column() {
    using var world = CreateRuntime().CreateWorld();
    var plain = world.Create();
    world.Add(plain, new Position(Vector3.Zero));
    var both = world.Create();
    world.Add(both, new Position(Vector3.Zero));
    world.Add(both, new Health(1));
    // Position is read, Health is only watched.
    var query = world.Query().Read<Position>().Changed<Health>().Prepare();
    Assert.Equal((1, 1), Count(query));
    using (var write = world.Write()) {
      write.Set(both, new Position(Vector3.One));
      write.Set(plain, new Position(Vector3.One));
    }

    Assert.Equal((0, 0), Count(query));
    using (var write = world.Write()) {
      write.Set(both, new Health(2));
    }

    Assert.Equal((1, 1), Count(query));
  }

  [Fact]
  public void Several_filters_deliver_a_chunk_when_any_of_their_components_changed() {
    using var world = CreateRuntime().CreateWorld();
    var entity = world.Create();
    world.Add(entity, new Position(Vector3.Zero));
    world.Add(entity, new Health(1));
    var query = world.Query().Changed<Position>().Changed<Health>().Prepare();
    Assert.Equal((1, 1), Count(query));
    using (var write = world.Write()) {
      write.Set(entity, new Health(2));
    }

    Assert.Equal((1, 1), Count(query));
    using (var write = world.Write()) {
      write.Set(entity, new Position(Vector3.One));
    }

    Assert.Equal((1, 1), Count(query));
    Assert.Equal((0, 0), Count(query));
  }

  [Fact]
  public void Arrivals_and_new_chunks_are_delivered_and_departures_are_not() {
    using var world = CreateRuntime().CreateWorld();
    var resident = world.Create();
    world.Add(resident, new Health(1));
    var leaving = world.Create();
    world.Add(leaving, new Health(2));
    var query = world.Query().Read<Health>().Changed<Health>().Prepare();
    Assert.Equal((1, 2), Count(query));
    world.Destroy(leaving);
    Assert.Equal((0, 0), Count(query));
    world.Add(world.Create(), new Health(3));
    Assert.Equal((1, 2), Count(query));
    // An archetype created after preparation is bound and delivered on its first traversal. On its way there the
    // entity arrived in the chunk that only has Health, which is delivered too, with the two that stayed.
    var placed = world.Create();
    world.Add(placed, new Health(4));
    world.Add(placed, new Position(Vector3.Zero));
    Assert.Equal((2, 3), Count(query));
    Assert.Equal((0, 0), Count(query));
    world.ValidateInvariants();
  }

  [Fact]
  public void A_read_traversal_updates_the_memory_without_advancing_the_World() {
    using var world = CreateRuntime().CreateWorld();
    CreateHealthy(world, 2);
    var query = world.Query().Read<Health>().Changed<Health>().Prepare();
    var version = world.ChangeVersion;
    Assert.Equal((1, 2), Count(query));
    Assert.Equal((0, 0), Count(query));
    Assert.Equal(version, world.ChangeVersion);
  }

  [Fact]
  public void Filters_on_tags_and_on_excluded_components_are_rejected() {
    using var world = CreateRuntime().CreateWorld();
    Assert.Throws<InvalidOperationException>(() => world.Query().Changed<Player>());
    Assert.Throws<ArgumentException>(() => world.Query().Changed<Health>().None<Health>().Prepare());
    // Watching a component the query also borrows, required or repeated, is fine.
    world.Query().Write<Health>().Changed<Health>().Changed<Health>().Prepare();
  }

  [Fact]
  public void Filter_on_an_optional_component_makes_it_required() {
    using var world = CreateRuntime().CreateWorld();
    world.Add(world.Create(), new Position(Vector3.Zero));
    var withHealth = world.Create();
    world.Add(withHealth, new Position(Vector3.Zero));
    world.Add(withHealth, new Health(1));
    var query = world.Query().Read<Position>().OptionalRead<Health>().Changed<Health>().Prepare();
    Assert.Equal((1, 1), Count(query));
  }

  [Fact]
  public void Filtered_traversals_allocate_nothing() {
    using var world = CreateRuntime().CreateWorld();
    var entities = CreateHealthy(world, MANY);
    var query = world.Query().Read<Health>().Changed<Health>().Prepare();
    long seen = 0;
    for (var iteration = 0; iteration < 128; iteration++) seen += WriteOneAndCount(world, query, entities[0]);
    var before = AllocationMeasurement.Start();
    for (var iteration = 0; iteration < 1000; iteration++) seen += WriteOneAndCount(world, query, entities[0]);
    var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
    Assert.Equal(0L, allocated);
    Assert.True(seen > 0);
  }

  private static long WriteOneAndCount(World world, PreparedQuery query, Entity entity) {
    using (var write = world.Write()) {
      write.Get<Health>(entity).Value++;
    }

    long rows = 0;
    using var scope = query.Read();
    foreach (var chunk in scope) rows += chunk.Count;
    return rows;
  }

  private static Entity[] CreateHealthy(World world, int count) {
    var entities = new Entity[count];
    for (var index = 0; index < count; index++) {
      entities[index] = world.Create();
      world.Add(entities[index], new Health(index));
    }

    return entities;
  }

  private static (int Chunks, int Rows) Count(PreparedQuery query) {
    var chunks = 0;
    var rows = 0;
    using var scope = query.Read();
    foreach (var chunk in scope) {
      chunks++;
      rows += chunk.Count;
    }

    return (chunks, rows);
  }
}

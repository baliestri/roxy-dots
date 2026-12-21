// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Roxy.Entities.Access;
using Roxy.Entities.Memory;
using Roxy.Entities.Queries;
using Roxy.Entities.Storage;
using Roxy.Entities.Tests.Fixtures;

namespace Roxy.Entities.Tests.Queries;

public sealed class QueryReadTests {
  [Fact]
  public void Prepared_read_query_observes_later_archetypes_and_current_chunks() {
    using var world = CreateRuntime().CreateWorld();
    var query = world.Query().Read<Position>().Prepare();
    var entity = world.Create();
    world.Add(entity, new Position(new Vector3(3, 4, 5)));
    var count = 0;
    using (var scope = query.Read()) {
      foreach (var chunk in scope) {
        Assert.Equal(chunk.Count, chunk.Entities.Length);
        Assert.Equal(chunk.Count, chunk.Read<Position>().Length);
        var positions = chunk.Read<Position>();
        var entities = chunk.Entities;
        for (var row = 0; row < positions.Length; row++) {
          Assert.Equal(entity, entities[row]);
          Assert.Equal(new Vector3(3, 4, 5), positions[row].Value);
          count++;
        }
      }
    }

    Assert.Equal(1, count);
    world.Destroy(entity);
    using var empty = query.Read();
    var iterator = empty.GetEnumerator();
    Assert.False(iterator.MoveNext());
  }

  [Fact]
  public void Query_prepared_after_data_reads_only_occupied_rows_and_declared_columns() {
    using var world = CreateRuntime().CreateWorld();
    var entity = world.Create();
    world.Add(entity, new Position(new Vector3(1, 2, 3)));
    world.Add(entity, new Velocity(new Vector3(4, 5, 6)));
    var query = world.Query().Read<Position>().Read<Velocity>().Prepare();
    using var scope = query.Read();
    var iterator = scope.GetEnumerator();
    Assert.True(iterator.MoveNext());
    var chunk = iterator.Current;
    Assert.Equal(1, chunk.Count);
    Assert.Equal(1, chunk.Entities.Length);
    Assert.Equal(entity, chunk.Entities[0]);
    Assert.Equal(new Vector3(1, 2, 3), Assert.Single(chunk.Read<Position>().ToArray()).Value);
    Assert.Equal(new Vector3(4, 5, 6), Assert.Single(chunk.Read<Velocity>().ToArray()).Value);
    Assert.False(iterator.MoveNext());
  }

  [Theory]
  [InlineData(0)]
  [InlineData(1)]
  [InlineData(2)]
  [InlineData(3)]
  [InlineData(4)]
  [InlineData(5)]
  [InlineData(6)]
  [InlineData(7)]
  [InlineData(8)]
  public void Public_selection_matches_independent_entity_sets(int selection) {
    using var world = CreateRuntime().CreateWorld();
    var (empty, position, velocity, both, tagged, health) = CreateSelectionEntities(world);
    var builder = world.Query();
    HashSet<Entity> expected;
    switch (selection) {
      case 0:
        expected = [empty, position, velocity, both, tagged, health];
        break;
      case 1:
        builder.All<Position>();
        expected = [position, both, tagged];
        break;
      case 2:
        builder.Any<Velocity>().Any<Player>();
        expected = [velocity, both, tagged];
        break;
      case 3:
        builder.Any<Velocity>().Any().Any<Player>().None<Velocity>();
        expected = [tagged];
        break;
      case 4:
        builder.All<Player>().None<Velocity>();
        expected = [tagged];
        break;
      case 5:
        builder.None<Position>();
        expected = [empty, velocity, health];
        break;
      case 6:
        builder.All<Position>().All<Velocity>().All<Player>();
        expected = [];
        break;
      case 7:
        builder.Read<Position>();
        expected = [position, both, tagged];
        break;
      default:
        builder.All<Position>().All<Position>().Any<Velocity>().Any<Velocity>().None<Player>().None<Player>();
        expected = [both];
        break;
    }

    Assert.True(expected.SetEquals(ReadEntities(builder.Prepare())));
  }

  [Fact]
  public void Builder_preparations_are_independent_snapshots_of_selection_and_access() {
    using var world = CreateRuntime().CreateWorld();
    var position = AddPosition(world, 1);
    var moving = AddPosition(world, 2);
    world.Add<Velocity>(moving);
    var tagged = AddPosition(world, 3);
    world.Add<Player>(tagged);
    var builder = world.Query().All<Position>();
    var entitiesOnly = builder.Prepare();
    var readable = builder.Read<Position>().Read<Position>().Prepare();
    var alternatives = builder.Any<Velocity>().Any().Any<Player>().Prepare();
    var excluded = builder.None<Velocity>().Prepare();
    var noMatch = builder.Read<Health>().Prepare();

    Assert.True(new HashSet<Entity> { position, moving, tagged }.SetEquals(ReadEntities(entitiesOnly)));
    Assert.True(new HashSet<Entity> { position, moving, tagged }.SetEquals(ReadEntities(readable)));
    Assert.True(new HashSet<Entity> { moving, tagged }.SetEquals(ReadEntities(alternatives)));
    Assert.True(new HashSet<Entity> { tagged }.SetEquals(ReadEntities(excluded)));
    Assert.Empty(ReadEntities(noMatch));
    using var first = entitiesOnly.Read();
    var iterator = first.GetEnumerator();
    Assert.True(iterator.MoveNext());
    AssertColumnRejected<Position>(iterator.Current);
    using var second = readable.Read();
    var readableIterator = second.GetEnumerator();
    Assert.True(readableIterator.MoveNext());
    Assert.NotEmpty(readableIterator.Current.Read<Position>().ToArray());
  }

  [Theory]
  [InlineData(0)]
  [InlineData(1)]
  [InlineData(2)]
  [InlineData(3)]
  public void Invalid_selections_are_rejected_on_preparation(int selection) {
    using var world = CreateRuntime().CreateWorld();
    var builder = world.Query();
    switch (selection) {
      case 0: builder.Any(); break;
      case 1: builder.All<Position>().None<Position>(); break;
      case 2: builder.Read<Position>().None<Position>(); break;
      default: builder.Any<Position>().Any<Velocity>().None<Position>().None<Velocity>(); break;
    }

    Assert.Throws<ArgumentException>(builder.Prepare);
    Assert.Empty(ReadEntities(world.Query().Prepare()));
  }

  [Fact]
  public void Unregistered_types_and_tag_data_access_are_rejected_without_implicit_registration() {
    using var world = CreateRuntime().CreateWorld();
    var builder = world.Query();
    Assert.Throws<InvalidOperationException>(builder.All<Value<int>>);
    Assert.Throws<InvalidOperationException>(builder.Any<Value<int>>);
    Assert.Throws<InvalidOperationException>(builder.None<Value<int>>);
    Assert.Throws<InvalidOperationException>(builder.Read<Value<int>>);
    Assert.Throws<InvalidOperationException>(builder.Read<Player>);
    Assert.Empty(ReadEntities(builder.Prepare()));
  }

  [Theory]
  [InlineData(0)]
  [InlineData(1)]
  [InlineData(2)]
  public void Filters_do_not_authorize_columns(int filter) {
    using var world = CreateRuntime().CreateWorld();
    var entity = AddPosition(world, 1);
    world.Add<Velocity>(entity);
    world.Add<Player>(entity);
    var builder = world.Query();
    switch (filter) {
      case 0: builder.All<Position>(); break;
      case 1: builder.Any<Position>(); break;
    }

    using var scope = builder.Prepare().Read();
    var iterator = scope.GetEnumerator();
    Assert.True(iterator.MoveNext());
    var chunk = iterator.Current;
    Assert.Equal(entity, chunk.Entities[0]);
    AssertColumnRejected<Position>(chunk);
    AssertColumnRejected<Velocity>(chunk);
    AssertColumnRejected<Health>(chunk);
    AssertColumnRejected<Player>(chunk);
    AssertColumnRejected<Value<int>>(chunk);
  }

  [Fact]
  public void Declaring_one_read_does_not_authorize_other_present_or_absent_types() {
    using var world = CreateRuntime().CreateWorld();
    var entity = AddPosition(world, 1);
    world.Add<Velocity>(entity);
    using var scope = world.Query().Read<Position>().Prepare().Read();
    var iterator = scope.GetEnumerator();
    Assert.True(iterator.MoveNext());
    Assert.Equal(1, iterator.Current.Read<Position>().Length);
    AssertColumnRejected<Velocity>(iterator.Current);
    AssertColumnRejected<Health>(iterator.Current);
    AssertColumnRejected<Player>(iterator.Current);
    AssertColumnRejected<Value<int>>(iterator.Current);
  }

  [Fact]
  [SuppressMessage("ReSharper", "DisposeOnUsingVariable", Justification =
    "Disposal must fail while readers are active; using guarantees eventual cleanup after their release.")]
  public void Multiple_query_and_world_readers_coexist_but_exclude_writes_structure_preparation_and_disposal() {
    var runtime = CreateRuntime();
    using var world = runtime.CreateWorld();
    var entity = AddPosition(world, 1);
    var query = world.Query().Read<Position>().Prepare();
    var builder = world.Query().All<Position>();
    var definition = QueryDefinition.Create(runtime.Components, [], [], false, [], []);
    var before = world.PrepareQuery(definition);
    using (var first = query.Read()) {
      using var second = query.Read();
      using var broad = world.Read();
      Assert.Equal(new Vector3(1), broad.Get<Position>(entity).Value);
      Assert.Throws<InvalidOperationException>(() => world.Write());
      Assert.Throws<InvalidOperationException>(() => world.Create());
      Assert.Throws<InvalidOperationException>(() => world.Destroy(entity));
      Assert.Throws<InvalidOperationException>(() => world.Add<Health>(entity));
      Assert.Throws<InvalidOperationException>(() => world.Remove<Position>(entity));
      Assert.Throws<InvalidOperationException>(builder.Prepare);
      Assert.Throws<InvalidOperationException>(() => world.PrepareQuery(definition));
      Assert.Throws<InvalidOperationException>(() => world.AcquireQuery(before, AccessKind.Write));
      Assert.Throws<InvalidOperationException>(world.Dispose);
      Assert.True(first.GetEnumerator().MoveNext());
      Assert.True(second.GetEnumerator().MoveNext());
    }

    Assert.Equal(before.Id + 1, world.PrepareQuery(definition).Id);
    world.Add<Health>(entity);
    world.ValidateInvariants();
  }

  [Fact]
  public void Existing_world_writer_excludes_query_reads_and_prepare_without_poisoning_the_plan() {
    using var world = CreateRuntime().CreateWorld();
    var entity = AddPosition(world, 1);
    var builder = world.Query().Read<Position>();
    var query = builder.Prepare();
    using (var write = world.Write()) {
      Assert.Throws<InvalidOperationException>(() => query.Read());
      Assert.Throws<InvalidOperationException>(builder.Prepare);
      write.Get<Position>(entity).Value = new Vector3(7);
    }

    Assert.Equal(new Vector3(7), ReadPositions(query)[entity]);
  }

  [Fact]
  [SuppressMessage("ReSharper", "DisposeOnUsingVariable", Justification =
    "The structural lease must reject disposal; using releases the World after the probe returns.")]
  [SuppressMessage("ReSharper", "AccessToDisposedClosure", Justification =
    "The allocator invokes the probe synchronously during Create and it is cleared before the outer using ends.")]
  public void Structural_acquisition_excludes_query_reads_and_preparation() {
    var allocator = new QueryProbeAllocator();
    using var world = CreateRuntime().CreateWorld(allocator);
    var builder = world.Query();
    var query = builder.Prepare();
    var probes = 0;
    allocator.DuringAllocate = () =>
    {
      probes++;
      Assert.Throws<InvalidOperationException>(() => query.Read());
      Assert.Throws<InvalidOperationException>(builder.Prepare);
      Assert.Throws<InvalidOperationException>(world.Dispose);
    };
    var entity = world.Create();
    allocator.DuringAllocate = null;
    Assert.Equal(1, probes);
    Assert.True(ReadEntities(query).SetEquals([entity]));
    world.ValidateInvariants();
  }

  [Fact]
  [SuppressMessage("ReSharper", "DisposeOnUsingVariable", Justification =
    "Explicit early disposal tests shared-token invalidation; using still releases the lease if an assertion fails.")]
  public void Copies_invalidate_all_views_and_old_disposal_cannot_release_a_recycled_lease() {
    using var world = CreateRuntime().CreateWorld();
    AddPosition(world, 1);
    var query = world.Query().Read<Position>().Prepare();
    using var scope = query.Read();
    var copy = scope;
    var iterator = scope.GetEnumerator();
    Assert.True(iterator.MoveNext());
    var chunk = iterator.Current;
    copy.Dispose();
    AssertAllInvalid<InvalidOperationException>(scope, iterator, chunk);
    using var fresh = query.Read();
    copy.Dispose();
    scope.Dispose();
    AssertAllInvalid<InvalidOperationException>(scope, iterator, chunk);
    var freshIterator = fresh.GetEnumerator();
    Assert.True(freshIterator.MoveNext());
    Assert.Equal(1, freshIterator.Current.Count);
    Assert.Throws<InvalidOperationException>(() => world.Create());
  }

  [Fact]
  public void Default_wrappers_reject_every_operation_but_scope_disposal_is_harmless() {
    QueryReadScope scope = default;
    scope.Dispose();
    scope.Dispose();
    AssertAllInvalid<InvalidOperationException>(scope, default, default);
  }

  [Fact]
  [SuppressMessage("ReSharper", "DisposeOnUsingVariable", Justification =
    "Early disposal is required before releasing native storage; using remains the exception-safe fallback.")]
  public void Expired_views_reject_before_touching_released_or_recreated_payloads() {
    using var world = CreateRuntime().CreateWorld();
    var entity = AddPosition(world, 1);
    var query = world.Query().Read<Position>().Prepare();
    using var oldScope = query.Read();
    var oldIterator = oldScope.GetEnumerator();
    Assert.True(oldIterator.MoveNext());
    var oldChunk = oldIterator.Current;
    oldScope.Dispose();
    world.Destroy(entity);
    Assert.Equal(0, world.GetStatistics().ChunkCount);
    AssertAllInvalid<InvalidOperationException>(oldScope, oldIterator, oldChunk);
    var replacement = AddPosition(world, 2);
    using var fresh = query.Read();
    oldScope.Dispose();
    AssertAllInvalid<InvalidOperationException>(oldScope, oldIterator, oldChunk);
    var iterator = fresh.GetEnumerator();
    Assert.True(iterator.MoveNext());
    Assert.Equal(replacement, iterator.Current.Entities[0]);
    Assert.Equal(new Vector3(2), iterator.Current.Read<Position>()[0].Value);
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void Current_requires_a_successful_move_and_repeated_end_stays_false(bool hasRows) {
    using var world = CreateRuntime().CreateWorld();
    if (hasRows) {
      AddPosition(world, 1);
    }

    using var scope = world.Query().Read<Position>().Prepare().Read();
    var iterator = scope.GetEnumerator();
    AssertCurrentInvalid(iterator);
    Assert.Equal(hasRows, iterator.MoveNext());
    if (hasRows) {
      Assert.Equal(1, iterator.Current.Count);
      Assert.False(iterator.MoveNext());
    }

    AssertCurrentInvalid(iterator);
    Assert.False(iterator.MoveNext());
    Assert.False(iterator.MoveNext());
    AssertCurrentInvalid(iterator);
  }

  [Fact]
  public void Enumerators_have_independent_positions_but_share_the_external_lease() {
    using var world = CreateRuntime().CreateWorld();
    AddPosition(world, 1);
    using var scope = world.Query().Read<Position>().Prepare().Read();
    var first = scope.GetEnumerator();
    var second = scope.GetEnumerator();
    Assert.True(first.MoveNext());
    var copy = first;
    AssertCurrentInvalid(second);
    Assert.True(second.MoveNext());
    Assert.False(first.MoveNext());
    Assert.Equal(1, copy.Current.Count);
    Assert.Equal(1, second.Current.Count);
  }

  [Fact]
  public void Foreach_break_does_not_release_scope_and_outer_using_releases_on_exit() {
    using var world = CreateRuntime().CreateWorld();
    AddPosition(world, 1);
    var query = world.Query().Read<Position>().Prepare();
    using (var scope = query.Read()) {
      foreach (var chunk in scope) {
        Assert.Equal(1, chunk.Count);
        break;
      }

      Assert.Throws<InvalidOperationException>(() => world.Create());
      Assert.True(scope.GetEnumerator().MoveNext());
    }

    world.Create();
  }

  [Fact]
  public void Outer_using_releases_scope_when_consumer_throws() {
    using var world = CreateRuntime().CreateWorld();
    AddPosition(world, 1);
    var query = world.Query().Read<Position>().Prepare();
    Assert.Throws<ArithmeticException>(() =>
    {
      using var scope = query.Read();
      foreach (var chunk in scope) {
        Assert.Equal(1, chunk.Count);
        throw new ArithmeticException("Consumer failed.");
      }
    });
    world.Create();
  }

  [Fact]
  [SuppressMessage("ReSharper", "DisposeOnUsingVariable", Justification =
    "Explicit disposal tests World-disposed guards; using preserves cleanup if assertions fail before disposal.")]
  public void Disposed_world_rejects_builder_prepared_query_and_all_old_views() {
    using var world = CreateRuntime().CreateWorld();
    AddPosition(world, 1);
    var builder = world.Query().Read<Position>();
    var query = builder.Prepare();
    using var scope = query.Read();
    var iterator = scope.GetEnumerator();
    Assert.True(iterator.MoveNext());
    var chunk = iterator.Current;
    scope.Dispose();
    world.Dispose();
    Assert.Throws<ObjectDisposedException>(world.Query);
    Assert.Throws<ObjectDisposedException>(() => query.Read());
    Assert.Throws<ObjectDisposedException>(builder.Prepare);
    Assert.Throws<ObjectDisposedException>(builder.All<Position>);
    Assert.Throws<ObjectDisposedException>(builder.Any);
    Assert.Throws<ObjectDisposedException>(builder.Any<Position>);
    Assert.Throws<ObjectDisposedException>(builder.None<Position>);
    Assert.Throws<ObjectDisposedException>(builder.Read<Position>);
    AssertAllInvalid<ObjectDisposedException>(scope, iterator, chunk);
    scope.Dispose();
  }

  [Fact]
  public void Read_rejects_a_real_write_plan_before_acquiring_any_lease() {
    var runtime = CreateRuntime();
    using var world = runtime.CreateWorld();
    var definition = QueryDefinition.Create(runtime.Components, [], [], false, [],
      [new QueryAccessEntry(runtime.Components.Resolve<Position>().Id, QueryAccessMode.Write)]);
    var plan = world.PrepareQuery(definition);
    var query = new PreparedQuery(world, plan);
    Assert.Throws<InvalidOperationException>(() => query.Read());
    Assert.Throws<InvalidOperationException>(() => world.AcquireQuery(plan, AccessKind.Read));
    var token = world.AcquireQuery(plan, AccessKind.Write);
    try {
      world.ValidateQueryAccess(plan, token, AccessKind.Write);
      Assert.Throws<InvalidOperationException>(() => world.ValidateQueryAccess(plan, token, AccessKind.Read));
      Assert.Throws<InvalidOperationException>(() => world.Query().Prepare());
    }
    finally {
      world.Release(token);
    }

    world.Create();
  }

  [Fact]
  public void Foreign_world_and_registry_plans_are_rejected_even_when_numeric_ids_match() {
    var runtime = CreateRuntime();
    using var world = runtime.CreateWorld();
    using var sibling = runtime.CreateWorld();
    var otherRuntime = CreateRuntime();
    using var foreign = otherRuntime.CreateWorld();
    var definition = QueryDefinition.Create(runtime.Components, [], [], false, [], []);
    var local = world.PrepareQuery(definition);
    var siblingPlan = sibling.PrepareQuery(definition);
    var foreignDefinition = QueryDefinition.Create(otherRuntime.Components, [], [], false, [], []);
    var foreignPlan = foreign.PrepareQuery(foreignDefinition);
    Assert.Equal(local.Id, siblingPlan.Id);
    Assert.Equal(local.Id, foreignPlan.Id);
    Assert.Throws<ArgumentException>(() => world.PrepareQuery(foreignDefinition));
    foreach (var plan in new[] { siblingPlan, foreignPlan }) {
      Assert.Throws<ArgumentException>(() => new PreparedQuery(world, plan).Read());
      Assert.Throws<ArgumentException>(() => world.AcquireQuery(plan, AccessKind.Write));
    }

    var token = world.AcquireQuery(local, AccessKind.Read);
    try {
      foreach (var plan in new[] { siblingPlan, foreignPlan })
        Assert.Throws<ArgumentException>(() => world.ValidateQueryAccess(plan, token, AccessKind.Read));
    }
    finally {
      world.Release(token);
    }

    world.Create();
  }

  [Theory]
  [InlineData((int)AccessKind.Structural)]
  [InlineData(-1)]
  [InlineData(100)]
  public void Query_access_rejects_structural_and_unknown_kinds(int kindValue) {
    var runtime = CreateRuntime();
    using var world = runtime.CreateWorld();
    var plan = world.PrepareQuery(QueryDefinition.Create(runtime.Components, [], [], false, [], []));
    var kind = (AccessKind)kindValue;
    Assert.Throws<ArgumentOutOfRangeException>(() => world.AcquireQuery(plan, kind));
    var token = world.AcquireQuery(plan, AccessKind.Read);
    try {
      Assert.Throws<ArgumentOutOfRangeException>(() => world.ValidateQueryAccess(plan, token, kind));
    }
    finally {
      world.Release(token);
    }

    world.Create();
  }

  [Fact]
  public void Internal_access_rejects_default_and_stale_tokens() {
    var runtime = CreateRuntime();
    using var world = runtime.CreateWorld();
    var plan = world.PrepareQuery(QueryDefinition.Create(runtime.Components, [], [], false, [], []));
    Assert.Throws<InvalidOperationException>(() => world.ValidateQueryAccess(plan, default, AccessKind.Read));
    var stale = world.AcquireQuery(plan, AccessKind.Read);
    world.Release(stale);
    var fresh = world.AcquireQuery(plan, AccessKind.Read);
    try {
      Assert.Equal(stale.Slot, fresh.Slot);
      Assert.NotEqual(stale.Generation, fresh.Generation);
      Assert.Throws<InvalidOperationException>(() => world.ValidateQueryAccess(plan, stale, AccessKind.Read));
      world.Release(stale);
      world.ValidateQueryAccess(plan, fresh, AccessKind.Read);
    }
    finally {
      world.Release(fresh);
    }
  }

  [Fact]
  public void Traversal_uses_live_chunk_lists_after_swapback_release_recreation_and_migration() {
    var runtime = CreateRuntime();
    using var world = runtime.CreateWorld();
    var query = world.Query().Read<Position>().Prepare();
    var capacity = ChunkLayout.Create([runtime.Components.Resolve<Position>()]).Capacity;
    var expected = new Dictionary<Entity, Vector3>();
    var created = new List<Entity>();
    for (var index = 0; index < capacity * 2 + 7; index++) {
      var entity = AddPosition(world, index);
      created.Add(entity);
      expected.Add(entity, new Vector3(index));
    }

    AssertPositions(expected, query);
    using (var scope = query.Read()) {
      var chunkCount = 0;
      foreach (var chunk in scope) {
        Assert.InRange(chunk.Count, 1, capacity);
        chunkCount++;
      }

      Assert.True(chunkCount >= 3);
    }

    // Remove from an interior row and force the final chunk to be released.
    world.Destroy(created[1]);
    expected.Remove(created[1]);
    for (var index = capacity * 2; index < created.Count; index++) {
      world.Destroy(created[index]);
      expected.Remove(created[index]);
    }

    AssertPositions(expected, query);
    for (var index = 0; index < capacity + 11; index++) {
      var entity = AddPosition(world, 10000 + index);
      expected.Add(entity, new Vector3(10000 + index));
    }

    AssertPositions(expected, query);
    for (var index = 2; index < 32; index++) world.Add<Player>(created[index]);
    AssertPositions(expected, query);
    for (var index = 2; index < 32; index += 2) world.Remove<Position>(created[index]);
    for (var index = 2; index < 32; index += 2) expected.Remove(created[index]);
    AssertPositions(expected, query);
    for (var index = 2; index < 32; index += 2) {
      world.Add(created[index], new Position(new Vector3(-index)));
      expected.Add(created[index], new Vector3(-index));
    }

    AssertPositions(expected, query);
    AssertCompleteReleaseAndRecreation(world, query, expected);
  }

  [Fact]
  public void Warm_prepared_traversal_allocates_no_framework_objects() {
    using var world = CreateRuntime().CreateWorld();
    for (var index = 0; index < 100; index++) AddPosition(world, index);
    var query = world.Query().Read<Position>().Prepare();
    for (var index = 0; index < 100; index++) SumPositions(query);
    var before = AllocationMeasurement.Start();
    var sum = 0f;
    for (var index = 0; index < 100; index++) sum += SumPositions(query);
    var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
    Assert.Equal(495000f, sum);
    Assert.Equal(0, allocated);
  }

  private static Entity AddPosition(World world, int value) {
    var entity = world.Create();
    world.Add(entity, new Position(new Vector3(value)));
    return entity;
  }

  private static (Entity Empty, Entity Position, Entity Velocity, Entity Both, Entity Tagged, Entity Health)
    CreateSelectionEntities(World world) {
    var empty = world.Create();
    var position = AddPosition(world, 1);
    var velocity = world.Create();
    world.Add<Velocity>(velocity);
    var both = AddPosition(world, 2);
    world.Add<Velocity>(both);
    var tagged = AddPosition(world, 3);
    world.Add<Player>(tagged);
    var health = world.Create();
    world.Add<Health>(health);
    return (empty, position, velocity, both, tagged, health);
  }

  private static void AssertCompleteReleaseAndRecreation(World world, PreparedQuery query,
    Dictionary<Entity, Vector3> expected) {
    foreach (var entity in expected.Keys) world.Destroy(entity);
    expected.Clear();
    AssertPositions(expected, query);
    Assert.Equal(0, world.GetStatistics().ChunkCount);
    var recreated = AddPosition(world, 42);
    expected.Add(recreated, new Vector3(42));
    AssertPositions(expected, query);
    world.ValidateInvariants();
  }

  private static HashSet<Entity> ReadEntities(PreparedQuery query) {
    var result = new HashSet<Entity>();
    using var scope = query.Read();
    foreach (var chunk in scope) {
      var entities = chunk.Entities;
      Assert.Equal(chunk.Count, entities.Length);
      foreach (var entity in entities) Assert.True(result.Add(entity), "Query returned a duplicate entity.");
    }

    return result;
  }

  private static Dictionary<Entity, Vector3> ReadPositions(PreparedQuery query) {
    var result = new Dictionary<Entity, Vector3>();
    using var scope = query.Read();
    foreach (var chunk in scope) {
      var entities = chunk.Entities;
      var positions = chunk.Read<Position>();
      Assert.Equal(chunk.Count, entities.Length);
      Assert.Equal(chunk.Count, positions.Length);
      for (var row = 0; row < positions.Length; row++)
        Assert.True(result.TryAdd(entities[row], positions[row].Value), "Query returned a duplicate entity.");
    }

    return result;
  }

  private static void AssertPositions(Dictionary<Entity, Vector3> expected, PreparedQuery query) {
    var actual = ReadPositions(query);
    Assert.True(expected.Keys.ToHashSet().SetEquals(actual.Keys));
    foreach (var (entity, value) in expected) Assert.Equal(value, actual[entity]);
  }

  private static float SumPositions(PreparedQuery query) {
    var sum = 0f;
    using var scope = query.Read();
    foreach (var chunk in scope) {
      var positions = chunk.Read<Position>();
      var entities = chunk.Entities;
      for (var row = 0; row < positions.Length; row++)
        sum += positions[row].Value.X + (entities[row].WorldId == 0 ? 1 : 0);
    }

    return sum;
  }

  private static void AssertColumnRejected<T>(QueryReadChunk chunk) where T : unmanaged, IComponent {
    try {
      chunk.Read<T>();
      Assert.Fail("Undeclared or unregistered column must be rejected.");
    }
    catch (InvalidOperationException) { }
  }

  private static void AssertCurrentInvalid(QueryReadScope.Enumerator iterator) {
    try {
      _ = iterator.Current;
      Assert.Fail("Current must reject an invalid position.");
    }
    catch (InvalidOperationException) { }
  }

  private static void AssertAllInvalid<TException>(QueryReadScope scope, QueryReadScope.Enumerator iterator,
    QueryReadChunk chunk) where TException : Exception {
    // No span obtained from an expired acquisition is dereferenced by these checks.
    for (var operation = 0; operation < 6; operation++) {
      try {
        switch (operation) {
          case 0: scope.GetEnumerator(); break;
          case 1: iterator.MoveNext(); break;
          case 2: _ = iterator.Current; break;
          case 3: _ = chunk.Count; break;
          case 4: _ = chunk.Entities; break;
          default: chunk.Read<Position>(); break;
        }
      }
      catch (Exception exception) {
        Assert.IsType<TException>(exception);
        continue;
      }

      Assert.Fail($"Invalid acquisition accepted operation {operation}.");
    }
  }

  private sealed class QueryProbeAllocator : INativeAllocator {
    internal Action? DuringAllocate { get; set; }

    public nint Allocate(nuint bytes, nuint alignment) {
      // Probe reentrancy while World owns the real structural lease, before allocating any memory.
      DuringAllocate?.Invoke();
      return AlignedNativeAllocator.Shared.Allocate(bytes, alignment);
    }

    public void Free(nint address)
      => AlignedNativeAllocator.Shared.Free(address);
  }
}

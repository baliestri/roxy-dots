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

public sealed class QueryWriteTests {
  [Fact]
  public void Write_query_updates_only_authorized_data() {
    using var world = CreateRuntime().CreateWorld();
    var entity = world.Create();
    world.Add(entity, new Position(new Vector3(1, 2, 3)));
    world.Add(entity, new Velocity(new Vector3(4, 5, 6)));
    var query = world.Query().Write<Position>().Read<Velocity>().Prepare();
    using (var scope = query.Write()) {
      foreach (var chunk in scope) {
        var positions = chunk.Write<Position>();
        var velocities = chunk.Read<Velocity>();
        for (var row = 0; row < positions.Length; row++) positions[row].Value += velocities[row].Value;
        try {
          chunk.Write<Velocity>();
          Assert.Fail("RO declaration must not authorize writes.");
        }
        catch (InvalidOperationException) { }
      }
    }

    using var read = world.Read();
    Assert.Equal(new Vector3(5, 7, 9), read.Get<Position>(entity).Value);
    Assert.Equal(new Vector3(4, 5, 6), read.Get<Velocity>(entity).Value);
  }

  [Fact]
  public void Write_scope_can_read_RW_columns_and_spans_cover_only_occupied_rows() {
    using var world = CreateRuntime().CreateWorld();
    var entity = AddPosition(world, 3);
    using var scope = world.Query().Write<Position>().Prepare().Write();
    var iterator = scope.GetEnumerator();
    Assert.True(iterator.MoveNext());
    var chunk = iterator.Current;
    Assert.Equal(1, chunk.Count);
    Assert.Equal(chunk.Count, chunk.Entities.Length);
    Assert.Equal(chunk.Count, chunk.Read<Position>().Length);
    var positions = chunk.Write<Position>();
    Assert.Equal(chunk.Count, positions.Length);
    positions[0].Value += new Vector3(4);
    Assert.Equal(new Vector3(7), chunk.Read<Position>()[0].Value);
    var entities = chunk.Entities;
    Assert.Equal(entity, entities[0]);
    Assert.Equal(typeof(ReadOnlySpan<Entity>), typeof(QueryWriteChunk).GetProperty(nameof(QueryWriteChunk.Entities))!
      .PropertyType);
    Assert.False(iterator.MoveNext());
  }

  [Fact]
  public void Read_rejects_public_RW_plan_before_acquiring_a_lease() {
    using var world = CreateRuntime().CreateWorld();
    var entity = AddPosition(world, 1);
    var query = world.Query().Write<Position>().Prepare();
    Assert.Throws<InvalidOperationException>(() => query.Read());
    using (var read = world.Read()) {
      Assert.Equal(new Vector3(1), read.Get<Position>(entity).Value);
    }

    using (var scope = query.Write()) {
      Assert.True(scope.GetEnumerator().MoveNext());
    }

    world.Create();
  }

  [Fact]
  public void RO_plan_can_acquire_Write_without_gaining_write_permissions() {
    using var world = CreateRuntime().CreateWorld();
    var entity = AddPosition(world, 5);
    var query = world.Query().Read<Position>().Prepare();
    using (var scope = query.Write()) {
      var iterator = scope.GetEnumerator();
      Assert.True(iterator.MoveNext());
      var chunk = iterator.Current;
      Assert.Equal(new Vector3(5), chunk.Read<Position>()[0].Value);
      AssertWriteRejected<Position>(chunk);
      Assert.Throws<InvalidOperationException>(() => query.Read());
    }

    using var read = query.Read();
    var reader = read.GetEnumerator();
    Assert.True(reader.MoveNext());
    Assert.Equal(entity, reader.Current.Entities[0]);
    Assert.Equal(new Vector3(5), reader.Current.Read<Position>()[0].Value);
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void RO_RW_conflicts_in_either_order_are_rejected_at_preparation(bool writeFirst) {
    using var world = CreateRuntime().CreateWorld();
    var builder = world.Query();
    if (writeFirst) {
      builder.Write<Position>().Read<Position>();
    }
    else {
      builder.Read<Position>().Write<Position>();
    }

    Assert.Throws<ArgumentException>(builder.Prepare);
    world.Create();
  }

  [Fact]
  public void Duplicate_writes_are_normalized_and_builder_snapshots_remain_independent() {
    using var world = CreateRuntime().CreateWorld();
    var entity = AddPosition(world, 1);
    var builder = world.Query().All<Position>();
    var entitiesOnly = builder.Prepare();
    var writable = builder.Write<Position>().Write<Position>().Prepare();
    var unmatched = builder.Read<Velocity>().Prepare();
    using (var scope = entitiesOnly.Write()) {
      var iterator = scope.GetEnumerator();
      Assert.True(iterator.MoveNext());
      AssertReadRejected<Position>(iterator.Current);
      AssertWriteRejected<Position>(iterator.Current);
    }

    using (var scope = writable.Write()) {
      var iterator = scope.GetEnumerator();
      Assert.True(iterator.MoveNext());
      Assert.Equal(entity, iterator.Current.Entities[0]);
      iterator.Current.Write<Position>()[0].Value = new Vector3(9);
      AssertReadRejected<Velocity>(iterator.Current);
    }

    using (var scope = unmatched.Write()) {
      Assert.False(scope.GetEnumerator().MoveNext());
    }

    builder.Read<Position>();
    Assert.Throws<ArgumentException>(builder.Prepare);
    using var valid = writable.Write();
    var validIterator = valid.GetEnumerator();
    Assert.True(validIterator.MoveNext());
    Assert.Equal(new Vector3(9), validIterator.Current.Read<Position>()[0].Value);
  }

  [Fact]
  public void Write_rejects_tags_unregistered_types_and_None_contradictions() {
    using var world = CreateRuntime().CreateWorld();
    var builder = world.Query();
    Assert.Throws<InvalidOperationException>(builder.Write<Player>);
    Assert.Throws<InvalidOperationException>(builder.Write<Value<int>>);
    // Failed declarations must not poison the otherwise empty builder.
    var entity = world.Create();
    using (var scope = builder.Prepare().Write()) {
      var iterator = scope.GetEnumerator();
      Assert.True(iterator.MoveNext());
      Assert.Equal(entity, iterator.Current.Entities[0]);
    }

    Assert.Throws<ArgumentException>(() => world.Query().Write<Position>().None<Position>().Prepare());
    Assert.Throws<ArgumentException>(() => world.Query().None<Position>().Write<Position>().Prepare());
  }

  [Theory]
  [InlineData(0)]
  [InlineData(1)]
  [InlineData(2)]
  [InlineData(3)]
  public void Filters_never_authorize_present_absent_tag_or_unregistered_columns(int filter) {
    using var world = CreateRuntime().CreateWorld();
    var entity = AddPosition(world, 1);
    world.Add<Velocity>(entity);
    world.Add<Player>(entity);
    var builder = world.Query();
    switch (filter) {
      case 0: builder.All<Position>().All<Player>(); break;
      case 1: builder.Any<Position>().Any<Player>(); break;
      case 2: builder.None<Health>(); break;
    }

    using var scope = builder.Prepare().Write();
    var iterator = scope.GetEnumerator();
    Assert.True(iterator.MoveNext());
    var chunk = iterator.Current;
    Assert.Equal(entity, chunk.Entities[0]);
    AssertBothRejected<Position>(chunk);
    AssertBothRejected<Velocity>(chunk);
    AssertBothRejected<Health>(chunk);
    AssertBothRejected<Player>(chunk);
    AssertBothRejected<Value<int>>(chunk);
  }

  [Fact]
  public void Declaring_RW_does_not_authorize_other_present_or_absent_columns() {
    using var world = CreateRuntime().CreateWorld();
    var entity = AddPosition(world, 1);
    world.Add<Velocity>(entity);
    using var scope = world.Query().Write<Position>().Prepare().Write();
    var iterator = scope.GetEnumerator();
    Assert.True(iterator.MoveNext());
    Assert.Equal(1, iterator.Current.Write<Position>().Length);
    AssertBothRejected<Velocity>(iterator.Current);
    AssertBothRejected<Health>(iterator.Current);
    AssertBothRejected<Player>(iterator.Current);
    AssertBothRejected<Value<int>>(iterator.Current);
  }

  [Fact]
  [SuppressMessage("ReSharper", "DisposeOnUsingVariable", Justification =
    "World disposal must reject an active writer; using guarantees cleanup after the writer is released.")]
  public void Query_write_excludes_all_other_access_structure_preparation_and_disposal() {
    using var world = CreateRuntime().CreateWorld();
    var entity = AddPosition(world, 1);
    var builder = world.Query().Write<Position>();
    var query = builder.Prepare();
    var readQuery = world.Query().Read<Position>().Prepare();
    using (var scope = query.Write()) {
      Assert.Throws<InvalidOperationException>(() => query.Write());
      Assert.Throws<InvalidOperationException>(() => readQuery.Write());
      Assert.Throws<InvalidOperationException>(() => readQuery.Read());
      Assert.Throws<InvalidOperationException>(() => world.Read());
      Assert.Throws<InvalidOperationException>(() => world.Write());
      Assert.Throws<InvalidOperationException>(() => world.Create());
      Assert.Throws<InvalidOperationException>(() => world.Destroy(entity));
      Assert.Throws<InvalidOperationException>(() => world.Add<Health>(entity));
      Assert.Throws<InvalidOperationException>(() => world.Remove<Position>(entity));
      Assert.Throws<InvalidOperationException>(builder.Prepare);
      Assert.Throws<InvalidOperationException>(world.Dispose);
      Assert.True(scope.GetEnumerator().MoveNext());
    }

    world.Add<Health>(entity);
    world.ValidateInvariants();
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void Broad_world_access_excludes_query_write_without_poisoning_its_plan(bool write) {
    using var world = CreateRuntime().CreateWorld();
    var entity = AddPosition(world, 1);
    var query = world.Query().Write<Position>().Prepare();
    if (write) {
      using var scope = world.Write();
      Assert.Throws<InvalidOperationException>(() => query.Write());
      scope.Get<Position>(entity).Value = new Vector3(7);
    }
    else {
      using var scope = world.Read();
      Assert.Throws<InvalidOperationException>(() => query.Write());
      Assert.Equal(new Vector3(1), scope.Get<Position>(entity).Value);
    }

    using var fresh = query.Write();
    var iterator = fresh.GetEnumerator();
    Assert.True(iterator.MoveNext());
    Assert.Equal(new Vector3(write ? 7 : 1), iterator.Current.Read<Position>()[0].Value);
  }

  [Fact]
  public void Query_reader_excludes_query_writer_until_released() {
    using var world = CreateRuntime().CreateWorld();
    AddPosition(world, 1);
    var reader = world.Query().Read<Position>().Prepare();
    var writer = world.Query().Write<Position>().Prepare();
    using (var scope = reader.Read()) {
      Assert.Throws<InvalidOperationException>(() => writer.Write());
      Assert.True(scope.GetEnumerator().MoveNext());
    }

    using var fresh = writer.Write();
    Assert.True(fresh.GetEnumerator().MoveNext());
  }

  [Fact]
  public void Structural_access_excludes_query_writes() {
    var allocator = new QueryProbeAllocator();
    using var world = CreateRuntime().CreateWorld(allocator);
    var query = world.Query().Write<Position>().Prepare();
    var probes = 0;
    allocator.DuringAllocate = () =>
    {
      probes++;
      Assert.Throws<InvalidOperationException>(() => query.Write());
    };
    world.Create();
    allocator.DuringAllocate = null;
    Assert.Equal(1, probes);
    using var scope = query.Write();
    Assert.False(scope.GetEnumerator().MoveNext());
  }

  [Fact]
  [SuppressMessage("ReSharper", "DisposeOnUsingVariable", Justification =
    "Explicit early disposal tests shared-token invalidation; using still releases the lease if an assertion fails.")]
  public void Copies_invalidate_views_and_repeated_old_disposal_cannot_release_a_recycled_lease() {
    using var world = CreateRuntime().CreateWorld();
    AddPosition(world, 1);
    var query = world.Query().Write<Position>().Prepare();
    using var scope = query.Write();
    var copy = scope;
    var iterator = scope.GetEnumerator();
    Assert.True(iterator.MoveNext());
    var chunk = iterator.Current;
    copy.Dispose();
    AssertAllInvalid<InvalidOperationException>(scope, iterator, chunk);
    using var fresh = query.Write();
    copy.Dispose();
    scope.Dispose();
    AssertAllInvalid<InvalidOperationException>(scope, iterator, chunk);
    var freshIterator = fresh.GetEnumerator();
    Assert.True(freshIterator.MoveNext());
    Assert.Equal(1, freshIterator.Current.Count);
    freshIterator.Current.Write<Position>()[0].Value = new Vector3(8);
    Assert.Throws<InvalidOperationException>(() => world.Read());
    Assert.Throws<InvalidOperationException>(() => world.Create());
  }

  [Fact]
  public void Default_wrappers_reject_all_operations_and_default_disposal_is_harmless() {
    QueryWriteScope scope = default;
    scope.Dispose();
    scope.Dispose();
    AssertAllInvalid<InvalidOperationException>(scope, default, default);
  }

  [Fact]
  [SuppressMessage("ReSharper", "DisposeOnUsingVariable", Justification =
    "Early disposal permits native storage release; using remains the exception-safe fallback.")]
  public void Expired_views_reject_before_touching_released_or_recreated_payloads() {
    using var world = CreateRuntime().CreateWorld();
    var entity = AddPosition(world, 1);
    var query = world.Query().Write<Position>().Prepare();
    using var oldScope = query.Write();
    var oldIterator = oldScope.GetEnumerator();
    Assert.True(oldIterator.MoveNext());
    var oldChunk = oldIterator.Current;
    oldScope.Dispose();
    world.Destroy(entity);
    Assert.Equal(0, world.GetStatistics().ChunkCount);
    AssertAllInvalid<InvalidOperationException>(oldScope, oldIterator, oldChunk);
    var replacement = AddPosition(world, 2);
    using var fresh = query.Write();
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

    using var scope = world.Query().Write<Position>().Prepare().Write();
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
  public void Enumerators_have_independent_positions_and_foreach_does_not_acquire_or_release_a_lease() {
    using var world = CreateRuntime().CreateWorld();
    AddPosition(world, 1);
    var query = world.Query().Write<Position>().Prepare();
    using (var scope = query.Write()) {
      var first = scope.GetEnumerator();
      var second = scope.GetEnumerator();
      Assert.True(first.MoveNext());
      var copy = first;
      AssertCurrentInvalid(second);
      Assert.True(second.MoveNext());
      Assert.False(first.MoveNext());
      Assert.Equal(1, copy.Current.Count);
      Assert.Equal(1, second.Current.Count);
      foreach (var chunk in scope) {
        Assert.Equal(1, chunk.Count);
        break;
      }

      Assert.Throws<InvalidOperationException>(() => world.Read());
      Assert.Throws<InvalidOperationException>(() => query.Write());
      Assert.True(scope.GetEnumerator().MoveNext());
    }

    world.Create();
  }

  [Fact]
  public void Outer_using_releases_write_acquisition_when_consumer_throws() {
    using var world = CreateRuntime().CreateWorld();
    AddPosition(world, 1);
    var query = world.Query().Write<Position>().Prepare();
    Assert.Throws<ArithmeticException>(() =>
    {
      using var scope = query.Write();
      foreach (var chunk in scope) {
        chunk.Write<Position>()[0].Value = new Vector3(9);
        throw new ArithmeticException("Consumer failed.");
      }
    });
    using (var scope = query.Write()) {
      var iterator = scope.GetEnumerator();
      Assert.True(iterator.MoveNext());
      Assert.Equal(new Vector3(9), iterator.Current.Read<Position>()[0].Value);
    }

    world.Create();
  }

  [Fact]
  [SuppressMessage("ReSharper", "DisposeOnUsingVariable", Justification =
    "Explicit disposal tests World-disposed guards; using preserves cleanup if assertions fail before disposal.")]
  public void Disposed_world_rejects_Write_builder_prepared_query_and_all_old_views() {
    using var world = CreateRuntime().CreateWorld();
    AddPosition(world, 1);
    var builder = world.Query().Write<Position>();
    var query = builder.Prepare();
    using var scope = query.Write();
    var iterator = scope.GetEnumerator();
    Assert.True(iterator.MoveNext());
    var chunk = iterator.Current;
    scope.Dispose();
    world.Dispose();
    Assert.Throws<ObjectDisposedException>(builder.Write<Position>);
    Assert.Throws<ObjectDisposedException>(builder.Prepare);
    Assert.Throws<ObjectDisposedException>(() => query.Write());
    Assert.Throws<ObjectDisposedException>(() => query.Read());
    AssertAllInvalid<ObjectDisposedException>(scope, iterator, chunk);
    scope.Dispose();
  }

  [Fact]
  public void Foreign_plans_are_rejected_before_acquiring_Write() {
    var runtime = CreateRuntime();
    using var world = runtime.CreateWorld();
    using var sibling = runtime.CreateWorld();
    var definition = QueryDefinition.Create(runtime.Components, [], [], false, [], []);
    var local = world.PrepareQuery(definition);
    var siblingPlan = sibling.PrepareQuery(definition);
    var otherRuntime = CreateRuntime();
    using var other = otherRuntime.CreateWorld();
    var foreignPlan = other.PrepareQuery(QueryDefinition.Create(otherRuntime.Components, [], [], false, [], []));
    Assert.Equal(local.Id, siblingPlan.Id);
    Assert.Equal(local.Id, foreignPlan.Id);
    foreach (var plan in new[] { siblingPlan, foreignPlan })
      Assert.Throws<ArgumentException>(() => new PreparedQuery(world, plan).Write());
    world.Create();
  }

  [Theory]
  [InlineData(0)]
  [InlineData(1)]
  [InlineData(2)]
  public void Every_Write_view_rejects_default_Read_or_stale_tokens_before_touching_storage(int tokenKind) {
    var runtime = CreateRuntime();
    using var world = runtime.CreateWorld();
    var plan = world.PrepareQuery(QueryDefinition.Create(runtime.Components, [], [], false, [], []));
    var token = default(AccessToken);
    var fresh = default(AccessToken);
    if (tokenKind == 1) {
      token = world.AcquireQuery(plan, AccessKind.Read);
    }

    if (tokenKind == 2) {
      token = world.AcquireQuery(plan, AccessKind.Write);
      world.Release(token);
      fresh = world.AcquireQuery(plan, AccessKind.Write);
      Assert.Equal(token.Slot, fresh.Slot);
      Assert.NotEqual(token.Generation, fresh.Generation);
    }

    try {
      AssertAllInvalid<InvalidOperationException>(new QueryWriteScope(world, plan, token),
        new QueryWriteScope.Enumerator(world, plan, token, 0), new QueryWriteChunk(world, plan, token, null!, null!));
      if (tokenKind == 2) {
        world.Release(token);
        world.ValidateQueryAccess(plan, fresh, AccessKind.Write);
      }
    }
    finally {
      world.Release(token);
      world.Release(fresh);
    }

    world.Create();
  }

  [Fact]
  public void Every_Write_view_rejects_a_foreign_plan_before_touching_storage() {
    var runtime = CreateRuntime();
    using var world = runtime.CreateWorld();
    using var sibling = runtime.CreateWorld();
    var definition = QueryDefinition.Create(runtime.Components, [], [], false, [], []);
    var local = world.PrepareQuery(definition);
    var foreign = sibling.PrepareQuery(definition);
    var token = world.AcquireQuery(local, AccessKind.Write);
    try {
      AssertAllInvalid<ArgumentException>(new QueryWriteScope(world, foreign, token),
        new QueryWriteScope.Enumerator(world, foreign, token, 0),
        new QueryWriteChunk(world, foreign, token, null!, null!));
      world.ValidateQueryAccess(local, token, AccessKind.Write);
    }
    finally {
      world.Release(token);
    }
  }

  [Fact]
  public void Empty_selection_and_no_matches_are_valid_Write_acquisitions() {
    using var world = CreateRuntime().CreateWorld();
    var all = world.Query().Prepare();
    var positions = world.Query().Write<Position>().Prepare();
    using (var scope = all.Write()) {
      Assert.False(scope.GetEnumerator().MoveNext());
    }

    var empty = world.Create();
    using (var scope = all.Write()) {
      var iterator = scope.GetEnumerator();
      Assert.True(iterator.MoveNext());
      Assert.Equal(empty, iterator.Current.Entities[0]);
      AssertBothRejected<Position>(iterator.Current);
    }

    using (var scope = positions.Write()) {
      Assert.False(scope.GetEnumerator().MoveNext());
    }

    world.Add(empty, new Position(new Vector3(42)));
    using var fresh = positions.Write();
    var current = fresh.GetEnumerator();
    Assert.True(current.MoveNext());
    Assert.Equal(new Vector3(42), current.Current.Write<Position>()[0].Value);
  }

  [Fact]
  public void Write_traverses_current_chunks_after_swapback_release_recreation_and_migration() {
    var runtime = CreateRuntime();
    using var world = runtime.CreateWorld();
    var query = world.Query().Write<Position>().Prepare();
    var capacity = ChunkLayout.Create([runtime.Components.Resolve<Position>()]).Capacity;
    var expected = new Dictionary<Entity, Vector3>();
    var created = new List<Entity>();
    for (var index = 0; index < capacity * 2 + 7; index++) {
      var entity = AddPosition(world, index);
      created.Add(entity);
      expected.Add(entity, new Vector3(index));
    }

    Assert.True(UpdateAndCheck(query, expected) >= 3);
    world.Destroy(created[1]);
    expected.Remove(created[1]);
    for (var index = capacity * 2; index < created.Count; index++) {
      world.Destroy(created[index]);
      expected.Remove(created[index]);
    }

    Assert.Equal(2, UpdateAndCheck(query, expected));
    for (var index = 0; index < capacity + 11; index++) {
      var entity = AddPosition(world, 10000 + index);
      expected.Add(entity, new Vector3(10000 + index));
    }

    Assert.True(UpdateAndCheck(query, expected) >= 3);
    for (var index = 2; index < 32; index++) world.Add<Player>(created[index]);
    UpdateAndCheck(query, expected);
    for (var index = 2; index < 32; index += 2) {
      world.Remove<Position>(created[index]);
      expected.Remove(created[index]);
    }

    UpdateAndCheck(query, expected);
    for (var index = 2; index < 32; index += 2) {
      world.Add(created[index], new Position(new Vector3(-index)));
      expected.Add(created[index], new Vector3(-index));
    }

    UpdateAndCheck(query, expected);
    AssertCompleteReleaseAndRecreation(world, query, expected);
  }

  private static void AssertCompleteReleaseAndRecreation(World world, PreparedQuery query,
    Dictionary<Entity, Vector3> expected) {
    foreach (var entity in expected.Keys) world.Destroy(entity);
    expected.Clear();
    Assert.Equal(0, UpdateAndCheck(query, expected));
    Assert.Equal(0, world.GetStatistics().ChunkCount);
    var replacement = AddPosition(world, 42);
    expected.Add(replacement, new Vector3(42));
    Assert.Equal(1, UpdateAndCheck(query, expected));
    world.ValidateInvariants();
  }

  [Fact]
  public void Warm_prepared_Write_traversal_allocates_no_framework_objects() {
    using var world = CreateRuntime().CreateWorld();
    for (var index = 0; index < 100; index++) AddPosition(world, index);
    var query = world.Query().Write<Position>().Prepare();
    for (var index = 0; index < 100; index++) IncrementAndSum(query);
    var before = AllocationMeasurement.Start();
    var sum = 0f;
    for (var index = 0; index < 100; index++) sum += IncrementAndSum(query);
    var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
    Assert.Equal(2000000f, sum);
    Assert.Equal(0, allocated);
  }

  private static Entity AddPosition(World world, int value) {
    var entity = world.Create();
    world.Add(entity, new Position(new Vector3(value)));
    return entity;
  }

  private static int UpdateAndCheck(PreparedQuery query, Dictionary<Entity, Vector3> expected) {
    var seen = new HashSet<Entity>();
    var chunks = 0;
    using var scope = query.Write();
    foreach (var chunk in scope) {
      chunks++;
      var entities = chunk.Entities;
      var positions = chunk.Write<Position>();
      var reads = chunk.Read<Position>();
      Assert.Equal(chunk.Count, entities.Length);
      Assert.Equal(chunk.Count, positions.Length);
      Assert.Equal(chunk.Count, reads.Length);
      for (var row = 0; row < positions.Length; row++) {
        var entity = entities[row];
        Assert.True(seen.Add(entity), "Query returned a duplicate entity.");
        Assert.Equal(expected[entity], positions[row].Value);
        positions[row].Value += Vector3.One;
        expected[entity] += Vector3.One;
        Assert.Equal(expected[entity], reads[row].Value);
      }
    }

    Assert.True(seen.SetEquals(expected.Keys));
    return chunks;
  }

  private static float IncrementAndSum(PreparedQuery query) {
    var sum = 0f;
    using var scope = query.Write();
    foreach (var chunk in scope) {
      var positions = chunk.Write<Position>();
      var reads = chunk.Read<Position>();
      var entities = chunk.Entities;
      for (var row = 0; row < positions.Length; row++) {
        positions[row].Value += Vector3.One;
        sum += reads[row].Value.X + (entities[row].WorldId == 0 ? 1 : 0);
      }
    }

    return sum;
  }

  private static void AssertBothRejected<T>(QueryWriteChunk chunk) where T : unmanaged, IComponent {
    AssertReadRejected<T>(chunk);
    AssertWriteRejected<T>(chunk);
  }

  private static void AssertReadRejected<T>(QueryWriteChunk chunk) where T : unmanaged, IComponent {
    try {
      chunk.Read<T>();
      Assert.Fail("Undeclared or unregistered column must reject Read.");
    }
    catch (InvalidOperationException) { }
  }

  private static void AssertWriteRejected<T>(QueryWriteChunk chunk) where T : unmanaged, IComponent {
    try {
      chunk.Write<T>();
      Assert.Fail("RO, undeclared or unregistered column must reject Write.");
    }
    catch (InvalidOperationException) { }
  }

  private static void AssertCurrentInvalid(QueryWriteScope.Enumerator iterator) {
    try {
      _ = iterator.Current;
      Assert.Fail("Current must reject an invalid position.");
    }
    catch (InvalidOperationException) { }
  }

  private static void AssertAllInvalid<TException>(QueryWriteScope scope, QueryWriteScope.Enumerator iterator,
    QueryWriteChunk chunk) where TException : Exception {
    // Only request public views; never dereference a span from an expired acquisition.
    for (var operation = 0; operation < 7; operation++) {
      try {
        switch (operation) {
          case 0: scope.GetEnumerator(); break;
          case 1: iterator.MoveNext(); break;
          case 2: _ = iterator.Current; break;
          case 3: _ = chunk.Count; break;
          case 4: _ = chunk.Entities; break;
          case 5: chunk.Read<Position>(); break;
          default: chunk.Write<Position>(); break;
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
      DuringAllocate?.Invoke();
      return AlignedNativeAllocator.Shared.Allocate(bytes, alignment);
    }

    public void Free(nint address)
      => AlignedNativeAllocator.Shared.Free(address);
  }
}

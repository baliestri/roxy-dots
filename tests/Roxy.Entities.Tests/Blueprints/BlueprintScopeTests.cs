// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Numerics;
using Roxy.Entities.Diagnostics;
using Roxy.Entities.Tests.Fixtures;
using static Roxy.Entities.Tests.Fixtures.EnableableComponents;

namespace Roxy.Entities.Tests.Blueprints;

/// <summary>Exercises creating many entities of a blueprint at once and filling them in.</summary>
public sealed class BlueprintScopeTests {
  /// <summary>Every preparation a creation of many goes through, first and later occurrences of the same stage.</summary>
  public static TheoryData<int, int> Stages
    => new() {
      { (int)PreparationStage.TargetAppend, 1 },
      { (int)PreparationStage.EntityPage, 1 },
      { (int)PreparationStage.EntityPage, 2 },
      { (int)PreparationStage.ChunkMetadata, 1 },
      { (int)PreparationStage.NativePayload, 1 },
      { (int)PreparationStage.NativePayload, 3 },
      { (int)PreparationStage.AfterNativePayload, 1 },
      { (int)PreparationStage.AfterNativePayload, 3 }
    };

  [Fact]
  public void The_entities_exist_with_their_defaults_when_the_call_returns() {
    using var world = CreateEnableableRuntime().CreateWorld();
    var blueprint = Mixed(world);
    var expected = blueprint.Create();
    blueprint.CreateMany(5000).Dispose();

    Assert.Equal(5001u, world.EntityCount);
    var seen = 0;
    var query = world.Query().Read<Position>().Read<Health>().Prepare();
    using (var scope = query.Read()) {
      foreach (var chunk in scope) {
        foreach (var position in chunk.Read<Position>()) Assert.Equal(Vector3.One, position.Value);
        foreach (var health in chunk.Read<Health>()) Assert.Equal(0, health.Value);
        for (var row = 0; row < chunk.Count; row++) {
          Assert.False(chunk.IsEnabled<Stunned>(row));
          Assert.True(chunk.IsEnabled<Visible>(row));
        }

        seen += chunk.Count;
      }
    }

    Assert.Equal(5001, seen);
    Assert.True(world.Exists(expected));
    world.ValidateInvariants();
  }

  [Fact]
  public void The_chunks_show_every_new_row_once_and_can_be_enumerated_again() {
    using var world = CreateEnableableRuntime().CreateWorld();
    var blueprint = Mixed(world);
    var older = new HashSet<Entity>();
    for (var index = 0; index < 10; index++) older.Add(blueprint.Create(new Health(-1)));
    var created = new List<Entity>();
    using (var rows = blueprint.CreateMany(3000)) {
      foreach (var chunk in rows) {
        var health = chunk.Write<Health>();
        Assert.Equal(chunk.Count, health.Length);
        Assert.Equal(chunk.Count, chunk.Entities.Length);
        for (var row = 0; row < health.Length; row++) {
          health[row] = new Health(created.Count);
          created.Add(chunk.Entities[row]);
        }
      }

      var again = new List<Entity>();
      foreach (var chunk in rows) again.AddRange(chunk.Entities);
      Assert.Equal(created, again);
    }

    Assert.Equal(3000, created.Distinct().Count());
    using (var read = world.Read()) {
      for (var index = 0; index < created.Count; index++)
        Assert.Equal(index, read.Get<Health>(created[index]).Value);
      foreach (var entity in older) Assert.Equal(-1, read.Get<Health>(entity).Value);
    }

    Assert.Empty(older.Intersect(created));
    world.ValidateInvariants();
  }

  [Fact]
  public void Rows_that_were_used_before_are_written_whole() {
    using var world = CreateEnableableRuntime().CreateWorld();
    var blueprint = Mixed(world);
    blueprint.Create();
    var used = new List<Entity>();
    using (var rows = blueprint.CreateMany(20)) {
      foreach (var chunk in rows) {
        chunk.Write<Health>().Fill(new Health(9));
        chunk.Write<Position>().Fill(new Position(Vector3.Zero));
        used.AddRange(chunk.Entities);
      }
    }

    using (var write = world.Write()) {
      foreach (var entity in used) {
        write.SetEnabled<Stunned>(entity, true);
        write.SetEnabled<Visible>(entity, false);
      }
    }

    foreach (var entity in used) world.Destroy(entity);
    var again = new List<Entity>();
    using (var rows = blueprint.CreateMany(20)) {
      foreach (var chunk in rows) again.AddRange(chunk.Entities);
    }

    Assert.Empty(used.Intersect(again));
    using var read = world.Read();
    foreach (var entity in again) {
      Assert.Equal(0, read.Get<Health>(entity).Value);
      Assert.Equal(Vector3.One, read.Get<Position>(entity).Value);
      Assert.False(read.IsEnabled<Stunned>(entity));
      Assert.True(read.IsEnabled<Visible>(entity));
    }
  }

  [Theory]
  [InlineData(1)]
  [InlineData(7)]
  [InlineData(100)]
  public void Chunks_with_room_are_filled_before_others_are_allocated(int destroyed) {
    var allocator = new TrackingNativeAllocator();
    using var world = CreateRuntime().CreateWorld(allocator);
    var blueprint = world.Blueprint().Add<Health>().Prepare();
    var entities = new List<Entity>();
    using (var rows = blueprint.CreateMany(4000)) {
      foreach (var chunk in rows) entities.AddRange(chunk.Entities);
    }

    // Leaves room in several chunks, and slots to be used again.
    for (var index = 0; index < destroyed; index++) world.Destroy(entities[index * 37]);
    var allocations = allocator.AllocateCalls;
    blueprint.CreateMany(destroyed).Dispose();

    Assert.Equal(allocations, allocator.AllocateCalls);
    Assert.Equal(4000u, world.EntityCount);
    Assert.Equal(4000u, world.GetStatistics().AllocatedSlots);
    world.ValidateInvariants();
  }

  [Fact]
  public void Freed_chunk_ids_are_used_again() {
    using var world = CreateRuntime().CreateWorld();
    var blueprint = world.Blueprint().Add<Health>().Prepare();
    for (var round = 0; round < 4; round++) {
      var entities = new List<Entity>();
      using (var rows = blueprint.CreateMany(3000 + round * 1000)) {
        foreach (var chunk in rows) entities.AddRange(chunk.Entities);
      }

      world.ValidateInvariants();
      foreach (var entity in entities) world.Destroy(entity);
      world.ValidateInvariants();
      Assert.Equal(0, world.GetStatistics().ChunkCount);
    }
  }

  [Fact]
  public void Creating_none_gives_an_empty_scope_that_holds_the_world() {
    using var world = CreateRuntime().CreateWorld();
    var blueprint = world.Blueprint().Add<Health>().Prepare();
    using (var rows = blueprint.CreateMany(0)) {
      foreach (var _ in rows) Assert.Fail("There is no chunk to show.");
      Assert.Throws<InvalidOperationException>(() => world.Create());
    }

    Assert.Equal(0u, world.EntityCount);
    Assert.Equal(0, world.GetStatistics().ChunkCount);
    world.Create();
  }

  [Fact]
  public void A_negative_count_is_refused_and_holds_nothing() {
    using var world = CreateRuntime().CreateWorld();
    var blueprint = world.Blueprint().Add<Health>().Prepare();
    Assert.Throws<ArgumentOutOfRangeException>(() => { blueprint.CreateMany(-1).Dispose(); });
    world.Create();
  }

  [Fact]
  public void Many_entities_without_components_can_be_created() {
    using var world = CreateRuntime().CreateWorld();
    var created = 0;
    using (var rows = world.Blueprint().Prepare().CreateMany(2500)) {
      foreach (var chunk in rows) created += chunk.Entities.Length;
    }

    Assert.Equal(2500, created);
    world.ValidateInvariants();
  }

  [Theory]
  [MemberData(nameof(Stages))]
  public void A_creation_of_many_that_fails_leaves_nothing_behind(int stageValue, int occurrence) {
    var faults = new PreparationFaults();
    var allocator = new TrackingNativeAllocator();
    using var world = CreateRuntime().CreateWorld(allocator, faults);
    var blueprint = world.Blueprint().Add<Health>().Prepare();
    var older = blueprint.Create(new Health(3));
    // The page the first entity needed exists, so more than two pages are asked for.
    faults.Arm((PreparationStage)stageValue, occurrence);

    Assert.Throws<OutOfMemoryException>(() => { blueprint.CreateMany(20_000).Dispose(); });

    faults.Disarm();
    Assert.Equal(1u, world.EntityCount);
    Assert.Equal(1u, world.GetStatistics().AllocatedSlots);
    Assert.Equal(1, world.GetStatistics().ChunkCount);
    Assert.Equal(1, allocator.ActiveBlocks);
    world.ValidateInvariants();
    using (var read = world.Read()) {
      Assert.Equal(3, read.Get<Health>(older).Value);
    }

    blueprint.CreateMany(20_000).Dispose();
    Assert.Equal(20_001u, world.EntityCount);
    world.ValidateInvariants();
  }

  [Fact]
  public void The_scope_its_enumerator_and_its_chunks_fail_after_it_is_disposed() {
    using var world = CreateRuntime().CreateWorld();
    var blueprint = world.Blueprint().Add<Health>().Prepare();
    var rows = blueprint.CreateMany(3);
    var enumerator = rows.GetEnumerator();
    Assert.True(enumerator.MoveNext());
    var chunk = enumerator.Current;
    rows.Dispose();
    rows.Dispose();
    // Another scope does not bring the first one back.
    using var other = blueprint.CreateMany(2);
    AssertInvalid(rows, static scope => scope.GetEnumerator());
    AssertInvalid(chunk, static stale => _ = stale.Count);
    AssertInvalid(chunk, static stale => _ = stale.Entities.Length);
    AssertInvalid(chunk, static stale => stale.Write<Health>());
    var failures = 0;
    try {
      enumerator.MoveNext();
    }
    catch (InvalidOperationException) {
      failures++;
    }

    try {
      _ = enumerator.Current;
    }
    catch (InvalidOperationException) {
      failures++;
    }

    Assert.Equal(2, failures);
  }

  [Fact]
  public void The_enumerator_has_no_chunk_before_the_first_and_after_the_last() {
    using var world = CreateRuntime().CreateWorld();
    using var rows = world.Blueprint().Add<Health>().Prepare().CreateMany(1);
    var enumerator = rows.GetEnumerator();
    AssertInvalid(enumerator, static position => _ = position.Current);
    Assert.True(enumerator.MoveNext());
    Assert.Equal(1, enumerator.Current.Count);
    Assert.False(enumerator.MoveNext());
    Assert.False(enumerator.MoveNext());
    AssertInvalid(enumerator, static position => _ = position.Current);
  }

  [Fact]
  public void Default_values_of_the_scope_types_fail_and_can_be_disposed() {
    default(BlueprintScope).Dispose();
    AssertInvalid(default, static scope => scope.GetEnumerator());
    AssertInvalid(default, static enumerator => enumerator.MoveNext());
    AssertInvalid(default, static chunk => _ = chunk.Count);
  }

  [Fact]
  public void Writing_a_tag_or_a_component_outside_the_blueprint_is_refused() {
    using var world = CreateRuntime().CreateWorld();
    using var rows = world.Blueprint().Add<Health>().Add<Player>().Prepare().CreateMany(1);
    foreach (var chunk in rows) {
      AssertInvalid(chunk, static refused => refused.Write<Player>());
      AssertInvalid(chunk, static refused => refused.Write<Position>());
      Assert.Equal(1, chunk.Write<Health>().Length);
    }
  }

  [Fact]
  public void Creating_many_is_one_change_that_includes_what_is_written() {
    using var world = CreateRuntime().CreateWorld();
    var blueprint = world.Blueprint().Add<Health>().Add<Position>().Prepare();
    var entity = blueprint.Create();
    var version = world.ChangeVersion;
    using (var rows = blueprint.CreateMany(10)) {
      foreach (var chunk in rows) chunk.Write<Health>().Clear();
    }

    Assert.Equal(version + 1, world.ChangeVersion);
    Assert.Equal(version + 1, world.GetColumnVersion<Health>(entity));
    Assert.Equal(version + 1, world.GetColumnVersion<Position>(entity));
  }

  [Fact]
  public void Warm_creation_of_many_into_chunks_with_room_allocates_nothing() {
    var allocator = new TrackingNativeAllocator();
    using var world = CreateEnableableRuntime().CreateWorld(allocator);
    var blueprint = Mixed(world);
    var created = new Entity[64];
    blueprint.Create();
    for (var iteration = 0; iteration < 8; iteration++) CreateAndDestroy(world, blueprint, created);
    var native = (allocator.AllocateCalls, allocator.FreeCalls);

    var before = AllocationMeasurement.Start();
    for (var iteration = 0; iteration < 64; iteration++) CreateAndDestroy(world, blueprint, created);
    var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

    Assert.Equal(0L, allocated);
    Assert.Equal(native, (allocator.AllocateCalls, allocator.FreeCalls));
    Assert.Equal(1u, world.EntityCount);
  }

  private static EntityBlueprint Mixed(World world)
    => world.Blueprint()
      .Add<Player>()
      .Add(new Position(Vector3.One))
      .Add<Health>()
      .AddDisabled<Stunned>()
      .Add<Visible>()
      .Prepare();

  private static void CreateAndDestroy(World world, EntityBlueprint blueprint, Entity[] created) {
    var count = 0;
    using (var rows = blueprint.CreateMany(created.Length)) {
      foreach (var chunk in rows) {
        chunk.Write<Health>().Fill(new Health(count));
        chunk.Entities.CopyTo(created.AsSpan(count));
        count += chunk.Count;
      }
    }

    foreach (var entity in created) world.Destroy(entity);
  }

  // Ref structs cannot be captured by the delegate Assert.Throws takes.
  private static void AssertInvalid(BlueprintScope scope, ScopeAction action) {
    var failed = false;
    try {
      action(scope);
    }
    catch (InvalidOperationException) {
      failed = true;
    }

    Assert.True(failed);
  }

  private static void AssertInvalid(BlueprintScope.Enumerator enumerator, EnumeratorAction action) {
    var failed = false;
    try {
      action(enumerator);
    }
    catch (InvalidOperationException) {
      failed = true;
    }

    Assert.True(failed);
  }

  private static void AssertInvalid(BlueprintChunk chunk, ChunkAction action) {
    var failed = false;
    try {
      action(chunk);
    }
    catch (InvalidOperationException) {
      failed = true;
    }

    Assert.True(failed);
  }

  private delegate void ScopeAction(BlueprintScope scope);

  private delegate void EnumeratorAction(BlueprintScope.Enumerator enumerator);

  private delegate void ChunkAction(BlueprintChunk chunk);
}

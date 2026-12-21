// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Tests.Fixtures;
using static Roxy.Entities.Tests.Fixtures.EnableableComponents;

namespace Roxy.Entities.Tests.Queries;

/// <summary>
///   Exercises queries over components that can be disabled. For a query, a disabled component is an absent one,
///   decided row by row: the spans stay whole and <c>Matches</c> tells which rows the query selects.
/// </summary>
public sealed class EnableableQueryTests {
  private const int MANY = 3000;

  [Fact]
  public void Column_skips_the_rows_where_its_component_is_disabled() {
    using var world = CreateEnableableRuntime().CreateWorld();
    Populate(world, 6);
    Assert.Equal([1, 3, 5], Select(world.Query().Read<Health>().Read<Stunned>().Prepare()));
    Assert.Equal([1, 3, 5], SelectWriting(world.Query().Read<Health>().Write<Stunned>().Prepare()));
  }

  [Fact]
  public void All_skips_the_rows_where_its_component_is_disabled() {
    using var world = CreateEnableableRuntime().CreateWorld();
    Populate(world, 6);
    Assert.Equal([1, 3, 5], Select(world.Query().Read<Health>().All<Stunned>().Prepare()));
    Assert.Equal([1, 2, 4, 5], Select(world.Query().Read<Health>().All<Visible>().Prepare()));
    Assert.Equal([1, 5], Select(world.Query().Read<Health>().All<Visible>().All<Stunned>().Prepare()));
  }

  [Fact]
  public void None_selects_the_rows_where_its_component_is_disabled_or_absent() {
    using var world = CreateEnableableRuntime().CreateWorld();
    Populate(world, 6);
    world.Add(world.Create(), new Health(100));
    // The archetype that has Stunned is no longer excluded: its disabled rows are selected.
    Assert.Equal([0, 2, 4, 100], Select(world.Query().Read<Health>().None<Stunned>().Prepare()));
    Assert.Equal([0, 3, 100], Select(world.Query().Read<Health>().None<Visible>().Prepare()));
    Assert.Equal([0, 100], Select(world.Query().Read<Health>().None<Visible>().None<Stunned>().Prepare()));
    // A type that cannot be disabled still excludes the whole archetype.
    var placed = world.Create();
    world.Add(placed, new Health(200));
    world.Add(placed, new Position(default));
    Assert.Equal([0, 2, 4, 100, 200], Select(world.Query().Read<Health>().None<Stunned>().Prepare()));
    Assert.Equal([0, 2, 4, 100], Select(world.Query().Read<Health>().None<Stunned>().None<Position>().Prepare()));
  }

  [Fact]
  public void Any_does_not_count_a_disabled_component_as_present() {
    using var world = CreateEnableableRuntime().CreateWorld();
    Populate(world, 6);
    Assert.Equal([1, 2, 3, 4, 5], Select(world.Query().Read<Health>().Any<Stunned>().Any<Visible>().Prepare()));
    Assert.Equal([1, 3, 5], Select(world.Query().Read<Health>().Any<Stunned>().Prepare()));
    // An alternative that cannot be disabled satisfies the group for every row of an archetype that has it.
    var player = world.Create();
    world.Add(player, new Health(50));
    world.Add(player, new Stunned(0));
    world.Add<Player>(player);
    using (var write = world.Write()) {
      write.SetEnabled<Stunned>(player, false);
    }

    Assert.Equal([1, 3, 5, 50], Select(world.Query().Read<Health>().Any<Stunned>().Any<Player>().Prepare()));
  }

  [Fact]
  public void Optional_component_is_borrowed_whole_and_tells_per_row_whether_it_is_enabled() {
    using var world = CreateEnableableRuntime().CreateWorld();
    Populate(world, 6);
    world.Add(world.Create(), new Health(100));
    var query = world.Query().Read<Health>().OptionalRead<Stunned>().Prepare();
    var enabled = new List<int>();
    var rows = 0;
    using (var scope = query.Read()) {
      foreach (var chunk in scope) {
        var health = chunk.Read<Health>();
        var has = chunk.TryRead<Stunned>(out var stunned);
        Assert.Equal(has ? chunk.Count : 0, stunned.Length);
        for (var row = 0; row < chunk.Count; row++) {
          // An optional component is no term of the selection.
          Assert.True(chunk.Matches(row));
          rows++;
          if (chunk.IsEnabled<Stunned>(row)) {
            Assert.True(has);
            enabled.Add(health[row].Value);
          }
        }
      }
    }

    Assert.Equal(7, rows);
    Assert.Equal([1, 3, 5], enabled.Order());
  }

  [Fact]
  public void Change_filter_skips_disabled_rows_and_sees_the_state_being_set() {
    using var world = CreateEnableableRuntime().CreateWorld();
    var entities = Populate(world, 6);
    var query = world.Query().Read<Health>().Changed<Stunned>().Prepare();
    Assert.Equal([1, 3, 5], Select(query));
    Assert.Empty(Select(query));
    using (var write = world.Write()) {
      write.SetEnabled<Stunned>(entities[0], true);
    }

    // Enabling is a change of the component, and the whole chunk is delivered again.
    Assert.Equal([0, 1, 3, 5], Select(query));
    Assert.Empty(Select(query));

    // A tag that can be disabled may be watched: its state is what changes.
    var tag = world.Query().Read<Health>().Changed<Visible>().Prepare();
    Assert.Equal([1, 2, 4, 5], Select(tag));
    Assert.Empty(Select(tag));
    using var commands = world.CreateCommandBuffer();
    commands.SetEnabled<Visible>(entities[3], true);
    Assert.True(commands.Playback().Succeeded);
    Assert.Equal([1, 2, 3, 4, 5], Select(tag));
    Assert.Throws<InvalidOperationException>(() => world.Query().Changed<Player>());
  }

  [Fact]
  public void A_chunk_without_a_selected_row_is_not_delivered() {
    using var world = CreateEnableableRuntime().CreateWorld();
    var entities = Populate(world, MANY);
    Assert.True(world.GetStatistics().ChunkCount > 2);
    var query = world.Query().Read<Health>().All<Stunned>().Prepare();
    var all = CountChunks(query);
    Assert.True(all > 2);
    using (var write = world.Write()) {
      foreach (var entity in entities) write.SetEnabled<Stunned>(entity, false);
    }

    Assert.Equal(0, CountChunks(query));
    Assert.Equal(all, CountChunks(world.Query().Read<Health>().None<Stunned>().Prepare()));
    using (var write = world.Write()) {
      write.SetEnabled<Stunned>(entities[^1], true);
    }

    Assert.Equal(1, CountChunks(query));
    Assert.Equal([MANY - 1], Select(query));
    world.ValidateInvariants();
  }

  [Fact]
  public void Matches_is_always_true_without_enableable_terms_and_rejects_rows_outside_the_chunk() {
    using var world = CreateEnableableRuntime().CreateWorld();
    Populate(world, 6);
    world.Add(world.Create(), new Health(100));
    // Stunned is on some entities, disabled on half of them, but it is no term of this query.
    var reading = world.Query().Read<Health>().Prepare();
    var query = world.Query().Write<Health>().Prepare();
    Assert.Equal([0, 1, 2, 3, 4, 5, 100], Select(reading));
    Assert.Equal([0, 1, 2, 3, 4, 5, 100], SelectWriting(query));
    var chunks = 0;
    using (var scope = reading.Read()) {
      foreach (var chunk in scope) {
        chunks++;
        Assert.True(Rejects(chunk, -1, false));
        Assert.True(Rejects(chunk, chunk.Count, false));
        Assert.True(Rejects(chunk, chunk.Count, true));
        Assert.True(Rejects(chunk, -1, true));
        // Asking about a type the chunk does not have is answered, not rejected.
        Assert.Equal(chunk.Has<Stunned>() && chunk.Read<Health>()[0].Value % 2 != 0, chunk.IsEnabled<Stunned>(0));
      }
    }

    Assert.Equal(2, chunks);
    using var writing = query.Write();
    foreach (var chunk in writing) {
      Assert.True(Rejects(chunk, chunk.Count, false));
      Assert.True(Rejects(chunk, -1, true));
      Assert.Equal(chunk.Has<Stunned>() && chunk.Read<Health>()[0].Value % 2 != 0, chunk.IsEnabled<Stunned>(0));
    }
  }

  [Fact]
  public void Rows_taken_once_per_chunk_agree_with_the_answers_given_row_by_row() {
    using var world = CreateEnableableRuntime().CreateWorld();
    Populate(world, MANY);
    world.Add(world.Create(), new Health(-1));
    PreparedQuery[] queries = [
      // Every row, the bits of one column, and several terms evaluated together.
      world.Query().Read<Health>().Prepare(),
      world.Query().Read<Health>().All<Stunned>().Prepare(),
      world.Query().Read<Health>().None<Visible>().Prepare(),
      world.Query().Read<Health>().All<Stunned>().None<Visible>().Prepare(),
      world.Query().Read<Health>().Any<Stunned>().Any<Visible>().Prepare()
    ];
    var rows = 0;
    foreach (var query in queries) {
      using var scope = query.Read();
      foreach (var chunk in scope) {
        var selected = chunk.SelectedRows();
        var stunned = chunk.EnabledRows<Stunned>();
        for (var row = 0; row < chunk.Count; row++) {
          Assert.Equal(chunk.Matches(row), selected.Contains(row));
          Assert.Equal(chunk.IsEnabled<Stunned>(row), stunned.Contains(row));
          rows++;
        }

        Assert.True(Rejects(selected, chunk.Count));
        Assert.True(Rejects(selected, -1));
        Assert.True(Rejects(stunned, chunk.Count));
      }
    }

    Assert.True(rows > MANY);
    // The default value belongs to no chunk.
    Assert.True(Rejects(default, 0));

    var writing = world.Query().Write<Health>().All<Stunned>().None<Visible>().Prepare();
    using var write = writing.Write();
    foreach (var chunk in write) {
      var selected = chunk.SelectedRows();
      var visible = chunk.EnabledRows<Visible>();
      for (var row = 0; row < chunk.Count; row++) {
        Assert.Equal(chunk.Matches(row), selected.Contains(row));
        Assert.Equal(chunk.IsEnabled<Visible>(row), visible.Contains(row));
      }
    }
  }

  [Fact]
  public void Traversal_with_row_checks_allocates_nothing() {
    using var world = CreateEnableableRuntime().CreateWorld();
    Populate(world, MANY);
    var query = world.Query().Read<Health>().All<Stunned>().None<Visible>().Prepare();
    long sum = 0;
    for (var iteration = 0; iteration < 64; iteration++) sum += Sum(query);
    var before = AllocationMeasurement.Start();
    for (var iteration = 0; iteration < 200; iteration++) sum += Sum(query);
    var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
    Assert.Equal(0L, allocated);
    Assert.True(sum > 0);
  }

  // Health carries the index. Stunned is disabled on even indices and Visible on multiples of three.
  private static Entity[] Populate(World world, int count) {
    var entities = new Entity[count];
    for (var index = 0; index < count; index++) {
      entities[index] = world.Create();
      world.Add(entities[index], new Health(index));
      world.Add(entities[index], new Stunned(index));
      world.Add<Visible>(entities[index]);
    }

    using var write = world.Write();
    for (var index = 0; index < count; index++) {
      write.SetEnabled<Stunned>(entities[index], index % 2 != 0);
      write.SetEnabled<Visible>(entities[index], index % 3 != 0);
    }

    return entities;
  }

  private static long Sum(PreparedQuery query) {
    long sum = 0;
    using var scope = query.Read();
    foreach (var chunk in scope) {
      var health = chunk.Read<Health>();
      var selected = chunk.SelectedRows();
      for (var row = 0; row < health.Length; row++)
        if (selected.Contains(row) &&
            chunk.Matches(row)) {
          sum += health[row].Value;
        }
    }

    return sum;
  }

  private static int[] Select(PreparedQuery query) {
    var selected = new List<int>();
    using var scope = query.Read();
    foreach (var chunk in scope) {
      var health = chunk.Read<Health>();
      var any = false;
      for (var row = 0; row < health.Length; row++)
        if (chunk.Matches(row)) {
          any = true;
          selected.Add(health[row].Value);
        }

      // A delivered chunk always has a selected row.
      Assert.True(any);
    }

    selected.Sort();
    return [.. selected];
  }

  private static int[] SelectWriting(PreparedQuery query) {
    var selected = new List<int>();
    using var scope = query.Write();
    foreach (var chunk in scope) {
      var health = chunk.Read<Health>();
      for (var row = 0; row < health.Length; row++)
        if (chunk.Matches(row)) {
          selected.Add(health[row].Value);
        }
    }

    selected.Sort();
    return [.. selected];
  }

  private static int CountChunks(PreparedQuery query) {
    var chunks = 0;
    using var scope = query.Read();
    foreach (var chunk in scope) chunks += chunk.Count > 0 ? 1 : 0;
    return chunks;
  }

  private static bool Rejects(QueryRows rows, int row) {
    try {
      _ = rows.Contains(row);
      return false;
    }
    catch (ArgumentOutOfRangeException) {
      return true;
    }
  }

  // A chunk is a ref struct, so it cannot be captured by the delegate Assert.Throws takes.
  private static bool Rejects(QueryReadChunk chunk, int row, bool state) {
    try {
      _ = state ? chunk.IsEnabled<Stunned>(row) : chunk.Matches(row);
      return false;
    }
    catch (ArgumentOutOfRangeException) {
      return true;
    }
  }

  private static bool Rejects(QueryWriteChunk chunk, int row, bool state) {
    try {
      _ = state ? chunk.IsEnabled<Stunned>(row) : chunk.Matches(row);
      return false;
    }
    catch (ArgumentOutOfRangeException) {
      return true;
    }
  }
}

// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.CodeAnalysis.Classification;
using Roxy.Entities.CodeAnalysis.Tests.Fixtures;
using Roxy.Entities.CodeAnalysis.Tests.Harness;
using static Roxy.Entities.CodeAnalysis.Tests.Fixtures.EnableableSystems;

namespace Roxy.Entities.CodeAnalysis.Tests;

/// <summary>
///   Exercises generated runners over components that can be disabled: a disabled component is an absent one, row
///   by row, and only a system that uses such a type pays for the check.
/// </summary>
public sealed class EnableableSystemTests {
  private const string PREAMBLE = """
    using Roxy.Entities;
    [Component] public struct Position : IComponent { public float X; }
    [Component] public struct Stunned : IEnableableComponent { public float Seconds; }
    [Tag] public struct Visible : IEnableableComponent;
    [Tag] public struct Player : IComponent;

    """;

  [Fact]
  public void Runner_skips_the_rows_where_a_column_is_disabled() {
    using var world = CreateWorld();
    var entities = Populate(world, 6);
    TickSystem.Prepare(world).Run(default);
    Assert.Equal([1, 3, 5], Ran(world, entities));
    using var read = world.Read();
    // The data of a disabled row was not touched.
    Assert.Equal(0, read.Get<Stunned>(entities[0]).Seconds);
    Assert.Equal(2, read.Get<Stunned>(entities[1]).Seconds);
  }

  [Fact]
  public void Runner_applies_every_filter_row_by_row() {
    using var world = CreateWorld();
    var entities = Populate(world, 6);
    ShownSystem.Prepare(world).Run(default);
    Assert.Equal([1, 2, 4, 5], Ran(world, entities));
    Reset(world, entities);
    // Excluding a type that can be disabled selects the rows in which it is disabled.
    FreeSystem.Prepare(world).Run(default);
    Assert.Equal([0, 2, 4], Ran(world, entities));
    Reset(world, entities);
    EitherSystem.Prepare(world).Run(default);
    Assert.Equal([1, 2, 3, 4, 5], Ran(world, entities));
  }

  [Fact]
  public void Optional_component_has_no_value_in_the_rows_where_it_is_disabled() {
    using var world = CreateWorld();
    var entities = Populate(world, 6);
    var bare = world.Create();
    world.Add(bare, new Health(0));
    PeekSystem.Prepare(world).Run(default);
    using var read = world.Read();
    for (var index = 0; index < entities.Length; index++)
      Assert.Equal(index % 2 != 0 ? 10 : 1, read.Get<Health>(entities[index]).Value);

    Assert.Equal(1, read.Get<Health>(bare).Value);
  }

  [Fact]
  public void State_recorded_by_a_system_is_seen_by_the_next_group_of_a_schedule() {
    using var world = CreateWorld();
    var entities = Populate(world, 6);
    using var schedule = world.Schedule()
      .Group("First", static group => group.Add<TickSystem>().Add<RecoverSystem>())
      .Group("Second", static group => group.Add<TickSystem>())
      .Build();
    schedule.Run();
    // Inside the first group the state is still the old one; after its playback nothing is enabled.
    Assert.Equal([1, 3, 5], Ran(world, entities));
    using var read = world.Read();
    foreach (var entity in entities) Assert.False(read.IsEnabled<Stunned>(entity));
  }

  [Fact]
  public void Change_filter_on_a_tag_that_can_be_disabled_reacts_to_its_state() {
    using var world = CreateWorld();
    var entities = Populate(world, 6);
    var runner = BlinkSystem.Prepare(world);
    runner.Run(default);
    runner.Run(default);
    Assert.Equal([1, 2, 4, 5], Ran(world, entities));
    using (var write = world.Write()) {
      write.SetEnabled<Visible>(entities[3], true);
    }

    runner.Run(default);
    runner.Run(default);
    // The whole chunk ran again, for every row in which the tag is enabled now.
    Assert.Equal([0, 2, 2, 1, 2, 2], Runs(world, entities));
  }

  [Fact]
  public void Warm_runner_with_row_checks_allocates_nothing() {
    using var world = CreateWorld();
    Populate(world, 1025);
    var runner = TickSystem.Prepare(world);
    var peek = PeekSystem.Prepare(world);
    for (var iteration = 0; iteration < 128; iteration++) {
      runner.Run(default);
      peek.Run(default);
    }

    // Retire unused allocation-context bytes outside the snapshot (dotnet/runtime#134724).
    GC.Collect(2, GCCollectionMode.Forced, true, false);
    var before = GC.GetAllocatedBytesForCurrentThread();
    for (var iteration = 0; iteration < 1000; iteration++) {
      runner.Run(default);
      peek.Run(default);
    }

    var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
    Assert.Equal(0L, allocated);
  }

  [Theory]
  // A column, and each kind of filter, over a type that can be disabled.
  [InlineData("", "ref Stunned s", true)]
  [InlineData("", "in Stunned s, ref Position p", true)]
  [InlineData("[WithAll<Visible>]", "ref Position p", true)]
  [InlineData("[WithAny<Visible>][WithAny<Player>]", "ref Position p", true)]
  [InlineData("[WithNone<Stunned>]", "ref Position p", true)]
  [InlineData("[WithChanged<Visible>]", "ref Position p", true)]
  // No such type: the loop is the one every other system has.
  [InlineData("", "ref Position p", false)]
  [InlineData("[WithAll<Player>][WithChanged<Position>]", "ref Position p, Entity e", false)]
  // An optional component is no term of the selection; it only asks about its own state.
  [InlineData("", "ref Position p, OptionalRead<Stunned> s", false)]
  public async Task Runner_checks_rows_only_when_the_system_uses_a_type_that_can_be_disabled(string filter,
    string parameters, bool expected) {
    var compilation = GeneratorHarness.Compile(PREAMBLE + System(filter, parameters));
    Assert.Empty(await GeneratorHarness.AnalyzeAsync(compilation, TestContext.Current.CancellationToken));
    var (output, result) = GeneratorHarness.RunGenerator(compilation);
    Assert.Empty(GeneratorHarness.Errors(output));
    var text = Assert.Single(result.GeneratedTrees).ToString();
    Assert.Equal(expected, text.Contains("if (!__rows.Contains(__row)) continue;", StringComparison.Ordinal));
    Assert.Equal(expected, text.Contains("SelectedRows(", StringComparison.Ordinal));
    if (expected) {
      // The selected rows are taken once per chunk, outside the row loop.
      Assert.True(text.IndexOf("var __rows = __chunk.SelectedRows();", StringComparison.Ordinal) <
                  text.IndexOf("for (var __row", StringComparison.Ordinal), text);
    }

    // Nothing validates access row by row.
    Assert.DoesNotContain("Matches(", text, StringComparison.Ordinal);
    var model = SystemClassifier.Classify(compilation.GetTypeByMetadataName("S")!,
      TestContext.Current.CancellationToken).Model!;
    Assert.Equal(expected, model.RowFilter);
  }

  [Fact]
  public void Optional_component_that_can_be_disabled_is_checked_per_row_and_a_common_one_is_not() {
    var compilation = GeneratorHarness.Compile(PREAMBLE + System("",
      "OptionalRead<Stunned> s, OptionalWrite<Position> p"));
    var (output, result) = GeneratorHarness.RunGenerator(compilation);
    Assert.Empty(GeneratorHarness.Errors(output));
    var text = Assert.Single(result.GeneratedTrees).ToString();
    Assert.Contains("__has0 && __enabled0.Contains(__row) ? new", text, StringComparison.Ordinal);
    Assert.Contains("__has1 ? new", text, StringComparison.Ordinal);
    var taken = text.IndexOf("var __enabled0 = __chunk.EnabledRows<global::Stunned>();", StringComparison.Ordinal);
    Assert.True(taken >= 0 && taken < text.IndexOf("for (var __row", StringComparison.Ordinal), text);
    Assert.DoesNotContain("EnabledRows<global::Position>", text, StringComparison.Ordinal);
    Assert.DoesNotContain("IsEnabled<", text, StringComparison.Ordinal);
    var model = SystemClassifier.Classify(compilation.GetTypeByMetadataName("S")!,
      TestContext.Current.CancellationToken).Model!;
    Assert.Equal([true, false], model.Parameters.Select(static parameter => parameter.Enableable));
  }

  private static string System(string filter, string parameters)
    => "[System]" + filter + " public readonly partial struct S : ISystem { public void Execute(" + parameters +
       ") { } }";

  // Health counts runs and starts at zero. Stunned is disabled on even indices and Visible on multiples of three.
  private static Entity[] Populate(World world, int count) {
    var entities = new Entity[count];
    for (var index = 0; index < count; index++) {
      entities[index] = world.Create();
      world.Add(entities[index], new Health(0));
      world.Add(entities[index], new Stunned(1));
      world.Add<Visible>(entities[index]);
    }

    using var write = world.Write();
    for (var index = 0; index < count; index++) {
      write.SetEnabled<Stunned>(entities[index], index % 2 != 0);
      write.SetEnabled<Visible>(entities[index], index % 3 != 0);
      if (index % 2 == 0) {
        write.Set(entities[index], new Stunned(0));
      }
    }

    return entities;
  }

  private static void Reset(World world, Entity[] entities) {
    using var write = world.Write();
    foreach (var entity in entities) write.Set(entity, new Health(0));
  }

  private static int[] Runs(World world, Entity[] entities) {
    using var read = world.Read();
    var runs = new int[entities.Length];
    for (var index = 0; index < entities.Length; index++) runs[index] = read.Get<Health>(entities[index]).Value;
    return runs;
  }

  private static int[] Ran(World world, Entity[] entities) {
    using var read = world.Read();
    var ran = new List<int>();
    for (var index = 0; index < entities.Length; index++)
      if (read.Get<Health>(entities[index]).Value != 0) {
        ran.Add(index);
      }

    return [.. ran];
  }

  private static World CreateWorld()
    => new RuntimeBuilder().AddModule<TestModule>().Build().CreateWorld();
}

// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Globalization;
using System.Numerics;
using Microsoft.CodeAnalysis;
using Roxy.Entities.CodeAnalysis.Classification;
using Roxy.Entities.CodeAnalysis.Tests.Fixtures;
using Roxy.Entities.CodeAnalysis.Tests.Harness;
using static Roxy.Entities.CodeAnalysis.Tests.Fixtures.ExpressiveSystems;

namespace Roxy.Entities.CodeAnalysis.Tests;

/// <summary>Exercises systems that only run over the chunks in which a component changed since their last run.</summary>
public sealed class ChangeFilterSystemTests {
  private const int MANY = 3000;

  private const string PREAMBLE = """
    using Roxy.Entities;
    [Component] public struct Position : IComponent { public float X; }
    [Component] public struct Armor : IComponent { public int Points; }
    [Tag] public struct Player : IComponent;

    """;

  [Fact]
  public void Runner_sees_everything_once_and_then_only_the_chunks_written_since() {
    using var world = CreateWorld();
    var entities = new Entity[MANY];
    for (var index = 0; index < MANY; index++) {
      entities[index] = world.Create();
      world.Add(entities[index], new Position(Vector3.Zero));
      world.Add(entities[index], new Health(0));
    }

    Assert.True(world.GetStatistics().ChunkCount > 2);
    var runner = BoundsSystem.Prepare(world);
    runner.Run(default);
    Assert.Equal(MANY, CountHealth(world, entities, 1));
    runner.Run(default);
    Assert.Equal(MANY, CountHealth(world, entities, 1));
    using (var write = world.Write()) {
      write.Set(entities[^1], new Position(Vector3.One));
    }

    runner.Run(default);
    // The chunk of the written entity ran again, and no other.
    var again = CountHealth(world, entities, 2);
    Assert.InRange(again, 1, MANY - 1);
    Assert.Equal(MANY - again, CountHealth(world, entities, 1));
    using var read = world.Read();
    Assert.Equal(2, read.Get<Health>(entities[^1]).Value);
    Assert.Equal(1, read.Get<Health>(entities[0]).Value);
  }

  [Fact]
  public void System_of_an_earlier_group_that_writes_the_component_makes_the_filtered_system_run() {
    using var world = CreateWorld();
    var entity = world.Create();
    world.Add(entity, new Position(Vector3.Zero));
    world.Add(entity, new Health(0));
    using var alone = world.Schedule().Group("Bounds", static group => group.Add<BoundsSystem>()).Build();
    alone.Run();
    alone.Run();
    alone.Run();
    Assert.Equal(1, HealthOf(world, entity));

    using var driven = world.Schedule()
      .Group("Move", static group => group.Add<DriftSystem>())
      .Group("Bounds", static group => group.Add<BoundsSystem>())
      .Build();
    driven.Run();
    driven.Run();
    driven.Run();
    Assert.Equal(4, HealthOf(world, entity));
    // The schedule that has no writer still sees what the other one wrote, once.
    alone.Run();
    alone.Run();
    Assert.Equal(5, HealthOf(world, entity));
  }

  [Fact]
  public void System_that_writes_the_component_it_waits_for_does_not_feed_itself() {
    using var world = CreateWorld();
    var entity = world.Create();
    world.Add(entity, new Health(0));
    var runner = RegenSystem.Prepare(world);
    runner.Run(default);
    runner.Run(default);
    runner.Run(default);
    Assert.Equal(1, HealthOf(world, entity));
    using (var write = world.Write()) {
      write.Get<Health>(entity).Value = 10;
    }

    runner.Run(default);
    runner.Run(default);
    Assert.Equal(11, HealthOf(world, entity));
  }

  [Fact]
  public void Two_instances_of_a_system_in_a_schedule_remember_separately() {
    using var world = CreateWorld();
    var entity = world.Create();
    world.Add(entity, new Position(Vector3.Zero));
    world.Add(entity, new Health(0));
    using var schedule = world.Schedule()
      .Group("Bounds", static group => group.Add<BoundsSystem>().Add<BoundsSystem>())
      .Build();
    schedule.Run();
    // Each instance had its own first run.
    Assert.Equal(2, HealthOf(world, entity));
    schedule.Run();
    Assert.Equal(2, HealthOf(world, entity));
  }

  [Fact]
  public void Filter_on_a_component_that_is_no_parameter_requires_and_watches_it() {
    using var world = CreateWorld();
    var still = world.Create();
    world.Add(still, new Health(0));
    var moving = world.Create();
    world.Add(moving, new Health(0));
    world.Add(moving, new Velocity(Vector3.Zero));
    var runner = WakeSystem.Prepare(world);
    runner.Run(default);
    runner.Run(default);
    Assert.Equal(0, HealthOf(world, still));
    Assert.Equal(1, HealthOf(world, moving));
    using (var write = world.Write()) {
      write.Set(moving, new Velocity(Vector3.One));
    }

    runner.Run(default);
    Assert.Equal(2, HealthOf(world, moving));
  }

  [Fact]
  public void Warm_filtered_runner_allocates_nothing() {
    using var world = CreateWorld();
    var entities = new Entity[1025];
    for (var index = 0; index < entities.Length; index++) {
      entities[index] = world.Create();
      world.Add(entities[index], new Position(Vector3.Zero));
      world.Add(entities[index], new Health(0));
    }

    var runner = BoundsSystem.Prepare(world);
    for (var iteration = 0; iteration < 128; iteration++) WriteOneAndRun(world, runner, entities[0]);
    // Retire unused allocation-context bytes outside the snapshot (dotnet/runtime#134724).
    GC.Collect(2, GCCollectionMode.Forced, true, false);
    var before = GC.GetAllocatedBytesForCurrentThread();
    for (var iteration = 0; iteration < 1000; iteration++) WriteOneAndRun(world, runner, entities[0]);
    var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
    Assert.Equal(0L, allocated);
    Assert.Equal(1128, HealthOf(world, entities[0]));
  }

  [Theory]
  [InlineData("[WithChanged<Player>]", "ref Position p", "WithChanged<Player>", "Player")]
  [InlineData("[WithChanged<Armor>][WithNone<Armor>]", "ref Position p", "WithChanged<Armor>", "Armor")]
  [InlineData("[WithNone<Armor>, WithChanged<Armor>]", "ref Position p", "WithChanged<Armor>", "Armor")]
  public async Task Invalid_change_filter_reports_its_error_on_the_attribute_and_generates_no_runner(string filter,
    string parameters, string locationText, string component) {
    var token = TestContext.Current.CancellationToken;
    var compilation = GeneratorHarness.Compile(PREAMBLE + System(filter, parameters));
    var diagnostic = Assert.Single(await GeneratorHarness.AnalyzeAsync(compilation, token));
    Assert.Equal("ROXY0117", diagnostic.Id);
    Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
    var text = await diagnostic.Location.SourceTree!.GetTextAsync(token);
    Assert.Equal(locationText, text.ToString(diagnostic.Location.SourceSpan));
    Assert.Contains("'" + component + "'", diagnostic.GetMessage(CultureInfo.InvariantCulture),
      StringComparison.Ordinal);
    Assert.Empty(GeneratorHarness.RunGenerator(compilation).Result.GeneratedTrees);
  }

  [Fact]
  public async Task Every_invalid_change_filter_is_reported_next_to_invalid_parameters() {
    var compilation = GeneratorHarness.Compile(PREAMBLE + System(
      "[WithChanged<Player>][WithChanged<Armor>][WithNone<Armor>]", "Position p"));
    var diagnostics = await GeneratorHarness.AnalyzeAsync(compilation, TestContext.Current.CancellationToken);
    Assert.Equal(["ROXY0104", "ROXY0117", "ROXY0117"],
      diagnostics.Select(static diagnostic => diagnostic.Id).Order(StringComparer.Ordinal), StringComparer.Ordinal);
  }

  [Theory]
  // The filtered component may be a column, read or written, an optional one, or no parameter at all.
  [InlineData("[WithChanged<Position>]", "in Position p")]
  [InlineData("[WithChanged<Position>]", "ref Position p")]
  [InlineData("[WithChanged<Armor>]", "ref Position p")]
  [InlineData("[WithChanged<Armor>]", "ref Position p, OptionalRead<Armor> a")]
  [InlineData("[WithChanged<Armor>][WithChanged<Position>]", "Entity e")]
  [InlineData("[WithChanged<Armor>][WithAll<Armor>][WithAny<Player>][WithNone<Player>]", "ref Position p")]
  public async Task Valid_change_filters_report_nothing_and_generate_a_runner_that_compiles(string filter,
    string parameters) {
    var compilation = GeneratorHarness.Compile(PREAMBLE + System(filter, parameters));
    Assert.Empty(await GeneratorHarness.AnalyzeAsync(compilation, TestContext.Current.CancellationToken));
    var (output, result) = GeneratorHarness.RunGenerator(compilation);
    Assert.Single(result.GeneratedTrees);
    Assert.Empty(GeneratorHarness.Errors(output));
  }

  [Fact]
  public void Change_filters_are_modeled_sorted_and_emitted_as_builder_calls() {
    var compilation = GeneratorHarness.Compile(PREAMBLE + System("[WithChanged<Position>][WithChanged<Armor>]",
      "Entity e"));
    var model = SystemClassifier.Classify(compilation.GetTypeByMetadataName("S")!,
      TestContext.Current.CancellationToken).Model!;
    Assert.Equal(["global::Armor", "global::Position"], model.Changed, StringComparer.Ordinal);
    var (output, result) = GeneratorHarness.RunGenerator(compilation);
    Assert.Empty(GeneratorHarness.Errors(output));
    var text = Assert.Single(result.GeneratedTrees).ToString();
    Assert.Contains(".Changed<global::Armor>()", text, StringComparison.Ordinal);
    Assert.Contains(".Changed<global::Position>()", text, StringComparison.Ordinal);
    // A system without the attribute asks for no change filter.
    var plain = GeneratorHarness.RunGenerator(GeneratorHarness.Compile(PREAMBLE + System("", "ref Position p")));
    Assert.DoesNotContain("Changed<", Assert.Single(plain.Result.GeneratedTrees).ToString(),
      StringComparison.Ordinal);
  }

  private static void WriteOneAndRun(World world, BoundsSystem.Runner runner, Entity entity) {
    using (var write = world.Write()) {
      write.Get<Position>(entity).Value.X++;
    }

    runner.Run(default);
  }

  private static int CountHealth(World world, Entity[] entities, int value) {
    using var read = world.Read();
    var count = 0;
    foreach (var entity in entities)
      if (read.Get<Health>(entity).Value == value) {
        count++;
      }

    return count;
  }

  private static int HealthOf(World world, Entity entity) {
    using var read = world.Read();
    return read.Get<Health>(entity).Value;
  }

  private static string System(string filter, string parameters)
    => "[System]" + filter + " public readonly partial struct S : ISystem { public void Execute(" + parameters +
       ") { } }";

  private static World CreateWorld()
    => new RuntimeBuilder().AddModule<TestModule>().Build().CreateWorld();
}

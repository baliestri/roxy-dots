// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Globalization;
using System.Numerics;
using Microsoft.CodeAnalysis;
using Roxy.Entities.CodeAnalysis.Classification;
using Roxy.Entities.CodeAnalysis.Models;
using Roxy.Entities.CodeAnalysis.Tests.Fixtures;
using Roxy.Entities.CodeAnalysis.Tests.Harness;
using static Roxy.Entities.CodeAnalysis.Tests.Fixtures.ExpressiveSystems;
using static Roxy.Entities.CodeAnalysis.Tests.Fixtures.ResourceSystems;

namespace Roxy.Entities.CodeAnalysis.Tests;

/// <summary>Exercises optional components taken as parameters of Execute: runners, classification, and errors.</summary>
public sealed class OptionalParameterTests {
  private const string PREAMBLE = """
    using Roxy.Entities;
    [Component] public struct Position : IComponent { public float X; }
    [Component] public struct Armor : IComponent { public int Points; }
    [Tag] public struct Player : IComponent;
    public struct Step { public float Value; }

    """;

  public static TheoryData<string, string, string, string> InvalidCases
    => new() {
      { "ROXY0116", "", "ref Position p, ref OptionalRead<Armor> a", "a" },
      { "ROXY0116", "", "ref Position p, in OptionalWrite<Armor> a", "a" },
      { "ROXY0116", "", "ref Position p, out OptionalRead<Armor> a", "a" },
      { "ROXY0105", "", "ref Armor armor, OptionalRead<Armor> a", "a" },
      { "ROXY0105", "", "OptionalRead<Armor> first, in Armor a", "a" },
      { "ROXY0105", "", "ref Position p, OptionalRead<Armor> first, OptionalWrite<Armor> a", "a" },
      { "ROXY0106", "", "ref Position p, OptionalRead<Player> a", "a" },
      { "ROXY0107", "[WithNone<Armor>]", "ref Position p, OptionalRead<Armor> a", "a" }
    };

  [Fact]
  public void Runner_runs_for_entities_with_and_without_the_optional_component() {
    using var world = CreateWorld();
    var exposed = world.Create();
    world.Add(exposed, new Health(100));
    var covered = world.Create();
    world.Add(covered, new Health(100));
    world.Add(covered, new Position(new Vector3(4, 0, 0)));
    DamageSystem.Prepare(world).Run(default);
    using var read = world.Read();
    Assert.Equal(90, read.Get<Health>(exposed).Value);
    Assert.Equal(95, read.Get<Health>(covered).Value);
  }

  [Fact]
  public void Optional_write_reaches_the_component_and_takes_write_access() {
    using var world = CreateWorld();
    var pushed = world.Create();
    world.Add(pushed, new Health(3));
    world.Add(pushed, new Velocity(Vector3.Zero));
    var still = world.Create();
    world.Add(still, new Health(3));
    var runner = PushSystem.Prepare(world);
    using (world.Read()) {
      // Every column is read only, yet the optional write needs exclusive access.
      Assert.Throws<InvalidOperationException>(() => runner.Run(default));
    }

    runner.Run(default);
    using var read = world.Read();
    Assert.Equal(new Vector3(3), read.Get<Velocity>(pushed).Value);
    Assert.False(read.Has<Velocity>(still));
  }

  [Fact]
  public void System_with_only_optional_components_runs_once_for_every_entity() {
    using var world = CreateWorld();
    world.Create();
    world.Add(world.Create(), new Health(5));
    world.Add(world.Create(), new Position(Vector3.One));
    world.SetResource(new Tally());
    CensusSystem.Prepare(world).Run(default);
    using var read = world.Read();
    Assert.Equal(new Tally { Rows = 3, Sum = 5 }, read.Resource<Tally>());
  }

  [Fact]
  public void Optional_components_combine_with_every_other_kind_of_parameter() {
    using var world = CreateWorld();
    var equipped = world.Create();
    world.Add(equipped, new Position(Vector3.Zero));
    world.Add(equipped, new Health(1));
    var bare = world.Create();
    world.Add(bare, new Position(Vector3.Zero));
    var ignored = world.Create();
    world.Add(ignored, new Health(1));
    world.SetResource(new Gravity { Y = 2 });
    using var commands = world.CreateCommandBuffer();
    EquipSystem.Prepare(world).Run(default, commands, new Health(10));
    Assert.True(commands.Playback().Succeeded);
    using var read = world.Read();
    Assert.Equal(13, read.Get<Health>(equipped).Value);
    Assert.Equal(10, read.Get<Health>(bare).Value);
    Assert.Equal(1, read.Get<Health>(ignored).Value);
  }

  [Fact]
  public void Archetypes_created_after_preparation_are_seen_with_or_without_the_optional_component() {
    using var world = CreateWorld();
    var runner = DamageSystem.Prepare(world);
    var exposed = world.Create();
    world.Add(exposed, new Health(50));
    var covered = world.Create();
    world.Add(covered, new Health(50));
    world.Add(covered, new Position(Vector3.Zero));
    runner.Run(default);
    using var read = world.Read();
    Assert.Equal(40, read.Get<Health>(exposed).Value);
    Assert.Equal(49, read.Get<Health>(covered).Value);
  }

  [Fact]
  public void Warm_runner_with_an_optional_component_allocates_nothing() {
    using var world = CreateWorld();
    for (var index = 0; index < 1025; index++) {
      var entity = world.Create();
      world.Add(entity, new Health(int.MaxValue));
      if (index % 2 == 0) {
        world.Add(entity, new Position(Vector3.Zero));
      }
    }

    var runner = DamageSystem.Prepare(world);
    DamageSystem system = default;
    for (var iteration = 0; iteration < 128; iteration++) runner.Run(in system);
    // Retire unused allocation-context bytes outside the snapshot (dotnet/runtime#134724).
    GC.Collect(2, GCCollectionMode.Forced, true, false);
    var before = GC.GetAllocatedBytesForCurrentThread();
    for (var iteration = 0; iteration < 1000; iteration++) runner.Run(in system);
    var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
    Assert.Equal(0L, allocated);
  }

  [Theory]
  [MemberData(nameof(InvalidCases))]
  public async Task Invalid_optional_parameter_reports_its_error_and_generates_no_runner(string id, string filter,
    string parameters, string locationText) {
    var token = TestContext.Current.CancellationToken;
    var compilation = GeneratorHarness.Compile(PREAMBLE + System(filter, parameters,
      parameters.Contains("out ", StringComparison.Ordinal) ? "a = default;" : string.Empty));
    var diagnostic = Assert.Single(await GeneratorHarness.AnalyzeAsync(compilation, token));
    Assert.Equal(id, diagnostic.Id);
    Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
    var text = await diagnostic.Location.SourceTree!.GetTextAsync(token);
    Assert.Equal(locationText, text.ToString(diagnostic.Location.SourceSpan));
    Assert.Contains("'" + locationText + "'", diagnostic.GetMessage(CultureInfo.InvariantCulture),
      StringComparison.Ordinal);
    Assert.Empty(GeneratorHarness.RunGenerator(compilation).Result.GeneratedTrees);
  }

  [Theory]
  [InlineData("", "ref Position p, OptionalRead<Armor> a")]
  [InlineData("", "OptionalWrite<Armor> a, in Position p")]
  [InlineData("", "OptionalRead<Armor> a")]
  [InlineData("", "OptionalRead<Armor> a, OptionalWrite<Position> p, Entity e, [Input] in Step s, CommandBuffer c")]
  // Requiring the component with a filter while taking it optionally is pointless, and allowed.
  [InlineData("[WithAll<Armor>]", "ref Position p, OptionalRead<Armor> a")]
  [InlineData("[WithAny<Armor>][WithAny<Player>]", "ref Position p, OptionalRead<Armor> a")]
  // The same type may still be an input or a resource: those are different storages.
  [InlineData("", "ref Position p, OptionalRead<Armor> a, [Input] in Armor bonus, [Resource] in Armor best")]
  public async Task Valid_optional_parameters_report_nothing_and_generate_a_runner_that_compiles(string filter,
    string parameters) {
    var compilation = GeneratorHarness.Compile(PREAMBLE + System(filter, parameters));
    Assert.Empty(await GeneratorHarness.AnalyzeAsync(compilation, TestContext.Current.CancellationToken));
    var (output, result) = GeneratorHarness.RunGenerator(compilation);
    Assert.Single(result.GeneratedTrees);
    Assert.Empty(GeneratorHarness.Errors(output));
  }

  [Fact]
  public void Optional_parameters_are_classified_by_their_wrapper_and_named_by_their_component() {
    var type = GeneratorHarness.Compile(PREAMBLE + System("", "OptionalWrite<Armor> a, in Position p, " +
                                                              "OptionalRead<Position> ignored"))
      .GetTypeByMetadataName("S")!;
    var classification = SystemClassifier.Classify(type, TestContext.Current.CancellationToken);
    // The third parameter repeats a column, so there is no model; the first two are checked on a valid system.
    Assert.Equal("ROXY0105", Assert.Single(classification.Violations).Id);
    type = GeneratorHarness.Compile(PREAMBLE + System("", "OptionalWrite<Armor> a, in Position p, " +
                                                          "OptionalRead<Player2> other") +
                                    " [Component] public struct Player2 : IComponent { public int X; }")
      .GetTypeByMetadataName("S")!;
    var model = SystemClassifier.Classify(type, TestContext.Current.CancellationToken).Model!;
    Assert.Equal([ParameterKind.OptionalWrite, ParameterKind.ReadColumn, ParameterKind.OptionalRead],
      model.Parameters.Select(static parameter => parameter.Kind));
    Assert.Equal(["global::Armor", "global::Position", "global::Player2"],
      model.Parameters.Select(static parameter => parameter.TypeName), StringComparer.Ordinal);
  }

  [Theory]
  [InlineData("in Position p, OptionalRead<Armor> a", "__query.Read()", ".OptionalRead<global::Armor>()",
    "__chunk.TryRead(__column1, out var __span1)",
    "new global::Roxy.Entities.OptionalRead<global::Armor>(in __span1[__row])")]
  [InlineData("in Position p, OptionalWrite<Armor> a", "__query.Write()", ".OptionalWrite<global::Armor>()",
    "__chunk.TryWrite(__column1, out var __span1)",
    "new global::Roxy.Entities.OptionalWrite<global::Armor>(ref __span1[__row])")]
  public void Runner_resolves_an_optional_column_once_per_chunk(string parameters, string scope, string builder,
    string perChunk, string perRow) {
    var compilation = GeneratorHarness.Compile(PREAMBLE + System("", parameters));
    var (output, result) = GeneratorHarness.RunGenerator(compilation);
    Assert.Empty(GeneratorHarness.Errors(output));
    var text = Assert.Single(result.GeneratedTrees).ToString();
    Assert.Contains(scope, text, StringComparison.Ordinal);
    Assert.Contains(builder, text, StringComparison.Ordinal);
    Assert.Contains(perRow, text, StringComparison.Ordinal);
    // The presence of the column is decided outside the row loop.
    var resolved = text.IndexOf(perChunk, StringComparison.Ordinal);
    Assert.True(resolved >= 0, text);
    Assert.True(resolved < text.IndexOf("for (var __row", StringComparison.Ordinal), text);
    // An optional component is never a required term of the query. It is still declared to a schedule, so only
    // the text that builds the query is searched.
    var start = text.IndexOf("world.Query()", StringComparison.Ordinal);
    Assert.True(start >= 0, text);
    var query = text[start..text.IndexOf(".Prepare();", start, StringComparison.Ordinal)];
    Assert.Contains(builder, query, StringComparison.Ordinal);
    Assert.DoesNotContain(".Read<global::Armor>()", query, StringComparison.Ordinal);
    Assert.DoesNotContain(".Write<global::Armor>()", query, StringComparison.Ordinal);
  }

  private static string System(string filter, string parameters, string body = "")
    => "[System]" + filter + " public readonly partial struct S : ISystem { public void Execute(" + parameters +
       ") { " + body + " } }";

  private static World CreateWorld()
    => new RuntimeBuilder().AddModule<TestModule>().Build().CreateWorld();
}

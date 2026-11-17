// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Globalization;
using System.Numerics;
using Microsoft.CodeAnalysis;
using Roxy.Entities.CodeAnalysis.Classification;
using Roxy.Entities.CodeAnalysis.Models;
using Roxy.Entities.CodeAnalysis.Tests.Fixtures;
using Roxy.Entities.CodeAnalysis.Tests.Harness;
using static Roxy.Entities.CodeAnalysis.Tests.Fixtures.ScheduledSystems;

namespace Roxy.Entities.CodeAnalysis.Tests;

/// <summary>Exercises a command buffer taken as a parameter of Execute: runners, classification, and errors.</summary>
public sealed class CommandParameterTests {
  private const string PREAMBLE = """
    using Roxy.Entities;
    [Component] public struct Position : IComponent { public float X; }
    public struct Gravity { public float Y; }

    """;

  public static TheoryData<string, string, string> InvalidCases
    => new() {
      { "ROXY0115", "in Position p, ref CommandBuffer c", "c" },
      { "ROXY0115", "in Position p, in CommandBuffer c", "c" },
      { "ROXY0115", "in Position p, out CommandBuffer c", "c" },
      { "ROXY0115", "in Position p, CommandBuffer a, CommandBuffer b", "b" },
      // An attribute decides the kind of the parameter first, so these keep their own errors.
      { "ROXY0113", "in Position p, [Resource] in CommandBuffer c", "c" },
      { "ROXY0108", "in Position p, [Input] in CommandBuffer c", "c" }
    };

  [Fact]
  public void Runner_hands_the_buffer_to_every_row_and_leaves_playback_to_the_caller() {
    using var world = CreateWorld();
    for (var index = 0; index < 3; index++) {
      var player = world.Create();
      world.Add(player, new Position(new Vector3(index + 1, 0, 0)));
      world.Add<Player>(player);
    }

    world.Add(world.Create(), new Position(Vector3.Zero));
    using var commands = world.CreateCommandBuffer();
    SpawnPerPlayerSystem.Prepare(world).Run(default, commands);
    // The runner only records; nothing changes until the caller plays the buffer back.
    Assert.Equal(4u, world.EntityCount);
    Assert.Equal(CommandBufferState.Recording, commands.State);
    Assert.Equal(new PlaybackResult(6, -1, PlaybackError.None), commands.Playback());
    Assert.Equal(7u, world.EntityCount);
  }

  [Fact]
  public void Buffer_comes_after_the_system_and_before_the_inputs() {
    using var world = CreateWorld();
    world.Add(world.Create(), new Position(new Vector3(1, 0, 0)));
    world.SetResource(new SpawnSettings { Health = 10 });
    using var commands = world.CreateCommandBuffer();
    SpawnScaledSystem.Prepare(world).Run(default, commands, new Health(100));
    Assert.True(commands.Playback().Succeeded);
    long health = 0;
    using var scope = world.Query().Read<Health>().Prepare().Read();
    foreach (var chunk in scope) {
      foreach (var value in chunk.Read<Health>()) health += value.Value;
    }

    Assert.Equal(111, health);
  }

  [Fact]
  public void Entity_of_the_row_can_be_recorded_into_the_buffer() {
    using var world = CreateWorld();
    var dead = world.Create();
    world.Add(dead, new Health(0));
    var alive = world.Create();
    world.Add(alive, new Health(5));
    using var commands = world.CreateCommandBuffer();
    ReapSystem.Prepare(world).Run(default, commands);
    Assert.True(commands.Playback().Succeeded);
    Assert.False(world.Exists(dead));
    Assert.True(world.Exists(alive));
  }

  [Fact]
  public void Null_buffer_is_rejected_before_any_access_is_taken() {
    using var world = CreateWorld();
    world.Add(world.Create(), new Health(0));
    var runner = ReapSystem.Prepare(world);
    using (world.Write()) {
      // With access already taken, a runner that acquired first would fail differently.
      Assert.Throws<ArgumentNullException>(() => runner.Run(default, null!));
    }

    Assert.Throws<ArgumentNullException>(() => runner.Run(default, null!));
    world.Destroy(world.Create());
  }

  [Fact]
  public void Buffer_of_another_World_is_accepted_by_the_runner() {
    using var world = CreateWorld();
    using var other = CreateWorld();
    var player = world.Create();
    world.Add(player, new Position(Vector3.One));
    world.Add<Player>(player);
    using var commands = other.CreateCommandBuffer();
    // The system creates entities and never records an entity of its own World, so this is legitimate.
    SpawnPerPlayerSystem.Prepare(world).Run(default, commands);
    Assert.True(commands.Playback().Succeeded);
    Assert.Equal(1u, world.EntityCount);
    Assert.Equal(1u, other.EntityCount);
  }

  [Theory]
  [MemberData(nameof(InvalidCases))]
  public async Task Invalid_buffer_parameter_reports_its_error_and_generates_no_runner(string id, string parameters,
    string locationText) {
    var token = TestContext.Current.CancellationToken;
    var compilation = GeneratorHarness.Compile(PREAMBLE + System(parameters,
      parameters.Contains("out ", StringComparison.Ordinal) ? "c = null!;" : string.Empty));
    var diagnostic = Assert.Single(await GeneratorHarness.AnalyzeAsync(compilation, token));
    Assert.Equal(id, diagnostic.Id);
    Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
    var text = await diagnostic.Location.SourceTree!.GetTextAsync(token);
    Assert.Equal(locationText, text.ToString(diagnostic.Location.SourceSpan));
    var message = diagnostic.GetMessage(CultureInfo.InvariantCulture);
    Assert.Contains("'" + locationText + "'", message, StringComparison.Ordinal);
    Assert.DoesNotContain("{0}", message, StringComparison.Ordinal);
    Assert.Empty(GeneratorHarness.RunGenerator(compilation).Result.GeneratedTrees);
  }

  [Theory]
  [InlineData("CommandBuffer c, in Position p")]
  [InlineData("in Position p, CommandBuffer c")]
  [InlineData("Entity e, CommandBuffer c, ref Position p, [Resource] in Gravity g, [Input] in Gravity step")]
  [InlineData("CommandBuffer c")]
  public async Task Valid_buffer_parameter_reports_nothing_and_generates_a_runner_that_compiles(
    string parameters) {
    var compilation = GeneratorHarness.Compile(PREAMBLE + System(parameters));
    Assert.Empty(await GeneratorHarness.AnalyzeAsync(compilation, TestContext.Current.CancellationToken));
    var (output, result) = GeneratorHarness.RunGenerator(compilation);
    Assert.Single(result.GeneratedTrees);
    Assert.Empty(GeneratorHarness.Errors(output));
  }

  [Fact]
  public async Task System_that_keeps_the_buffer_in_a_field_is_unaffected() {
    const string SOURCE =
      "[System] public readonly partial struct S(CommandBuffer commands) : ISystem { public void Execute(Entity e, in Position p) => commands.Destroy(e); }";
    var compilation = GeneratorHarness.Compile(PREAMBLE + SOURCE);
    Assert.Empty(await GeneratorHarness.AnalyzeAsync(compilation, TestContext.Current.CancellationToken));
    var text = Assert.Single(GeneratorHarness.RunGenerator(compilation).Result.GeneratedTrees).ToString();
    Assert.Contains("public void Run(in S system)", text, StringComparison.Ordinal);
  }

  [Fact]
  public void Buffer_is_classified_as_commands_and_keeps_its_position() {
    var type = GeneratorHarness.Compile(PREAMBLE + System("in Position p, CommandBuffer c, [Input] in Gravity g"))
      .GetTypeByMetadataName("S")!;
    var model = SystemClassifier.Classify(type, TestContext.Current.CancellationToken).Model!;
    Assert.Equal([ParameterKind.ReadColumn, ParameterKind.Commands, ParameterKind.Input],
      model.Parameters.Select(static parameter => parameter.Kind));
  }

  [Fact]
  public void Runner_takes_the_buffer_as_an_argument_and_keeps_it_out_of_the_query() {
    var compilation = GeneratorHarness.Compile(PREAMBLE + System("in Position system, CommandBuffer @in, " +
                                                                 "[Input] in Gravity g"));
    var (output, result) = GeneratorHarness.RunGenerator(compilation);
    var text = Assert.Single(result.GeneratedTrees).ToString();
    Assert.Empty(GeneratorHarness.Errors(output));
    // The system parameter steps aside for a user parameter named like it, and keywords stay escaped.
    Assert.Contains(
      "public void Run(in S system_, global::Roxy.Entities.CommandBuffer @in, in global::Gravity @g)", text,
      StringComparison.Ordinal);
    Assert.Contains("global::System.ArgumentNullException.ThrowIfNull(@in);", text, StringComparison.Ordinal);
    Assert.True(text.IndexOf("ThrowIfNull(@in)", StringComparison.Ordinal) <
                text.IndexOf("using var __scope", StringComparison.Ordinal), text);
    Assert.DoesNotContain("CommandBuffer>()", text, StringComparison.Ordinal);
  }

  private static string System(string parameters, string body = "")
    => "[System] public readonly partial struct S : ISystem { public void Execute(" + parameters + ") { " + body +
       " } }";

  private static World CreateWorld()
    => new RuntimeBuilder().AddModule<TestModule>().Build().CreateWorld();
}

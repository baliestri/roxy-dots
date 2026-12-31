// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Collections.Immutable;
using System.Globalization;
using Microsoft.CodeAnalysis;
using Roxy.Entities.CodeAnalysis.Tests.Harness;

namespace Roxy.Entities.CodeAnalysis.Tests;

/// <summary>Exercises the warning about structural changes written directly in Execute.</summary>
public sealed class StructuralCallTests {
  private const string PREAMBLE = """
    using Roxy.Entities;
    [Component] public struct Position : IComponent { public float X; }
    [Component] public struct Health : IComponent { public int Value; }
    [BufferElement] public struct Item : IBufferElement { public int Value; }
    public sealed class Services { public World World = null!; public CommandBuffer Commands = null!; public EntityBlueprint Blueprint = null!; public PreparedQuery Query = null!; }

    """;

  [Theory]
  [InlineData("services.World.Create();", "services.World.Create()")]
  [InlineData("services.World.Destroy(entity);", "services.World.Destroy(entity)")]
  [InlineData("services.World.Add<Health>(entity);", "services.World.Add<Health>(entity)")]
  [InlineData("services.World.Add(entity, new Health());", "services.World.Add(entity, new Health())")]
  [InlineData("services.World.AddBuffer<Item>(entity, [new Item()]);",
    "services.World.AddBuffer<Item>(entity, [new Item()])")]
  [InlineData("services.World.Remove<Health>(entity);", "services.World.Remove<Health>(entity)")]
  [InlineData("services.World.Clone(entity);", "services.World.Clone(entity)")]
  [InlineData("services.World.CloneMany(entity, 3).Dispose();", "services.World.CloneMany(entity, 3)")]
  [InlineData("services.World.Destroy(services.Query);", "services.World.Destroy(services.Query)")]
  [InlineData("services.World.Add<Health>(services.Query);", "services.World.Add<Health>(services.Query)")]
  [InlineData("services.World.Add(services.Query, new Health());",
    "services.World.Add(services.Query, new Health())")]
  [InlineData("services.World.AddBuffer<Item>(services.Query, [new Item()]);",
    "services.World.AddBuffer<Item>(services.Query, [new Item()])")]
  [InlineData("services.World.Remove<Health>(services.Query);", "services.World.Remove<Health>(services.Query)")]
  [InlineData("services.Commands.Playback();", "services.Commands.Playback()")]
  [InlineData("services.World.SetResource(new Health());", "services.World.SetResource(new Health())")]
  [InlineData("services.World.RemoveResource<Health>();", "services.World.RemoveResource<Health>()")]
  [InlineData("services.Blueprint.Create();", "services.Blueprint.Create()")]
  [InlineData("services.Blueprint.Create(new Health());", "services.Blueprint.Create(new Health())")]
  [InlineData("services.Blueprint.CreateMany(3).Dispose();", "services.Blueprint.CreateMany(3)")]
  [InlineData("var world = services.World; System.Action a = () => world.Create(); a();", "world.Create()")]
  [InlineData("var world = services.World; void Local() { world.Destroy(entity); } Local();",
    "world.Destroy(entity)")]
  public async Task Direct_structural_call_in_execute_is_a_warning_at_the_invocation(string body, string text) {
    var source = System(body);
    var diagnostic = Assert.Single(await AnalyzeAsync(source));
    Assert.Equal("ROXY0110", diagnostic.Id);
    Assert.Equal(DiagnosticSeverity.Warning, diagnostic.Severity);
    Assert.Equal(text, Text(diagnostic));
    var message = diagnostic.GetMessage(CultureInfo.InvariantCulture);
    Assert.DoesNotContain("{0}", message, StringComparison.Ordinal);
    Assert.Matches("'(World|CommandBuffer|EntityBlueprint)\\.[A-Za-z]+'", message);
    AssertGeneratesARunnerThatCompiles(source);
  }

  [Theory]
  [InlineData("services.Commands.Add(entity, new Health());")]
  [InlineData("services.Commands.Add<Health>(entity);")]
  [InlineData("services.Commands.Remove<Health>(entity);")]
  [InlineData("services.Commands.Set(entity, new Health());")]
  [InlineData("services.Commands.Destroy(entity);")]
  [InlineData("services.Commands.Reset();")]
  // Recording a creation is the supported way to create an entity from a system.
  [InlineData("services.Commands.Create();")]
  [InlineData("services.Commands.Add(services.Commands.Create(), new Health());")]
  [InlineData("services.Commands.Clone(entity);")]
  [InlineData("services.Commands.Clone(services.Commands.Clone(entity));")]
  [InlineData("_ = services.World.HasResource<Health>();")]
  [InlineData("using var read = services.World.Read();")]
  [InlineData("_ = services.World.Exists(entity);")]
  // A question about a query changes nothing.
  [InlineData("_ = services.Query.Count();")]
  [InlineData("_ = services.World.CreateCommandBuffer();")]
  [InlineData("Helper(services, entity);")]
  public async Task Recording_reading_and_indirect_calls_are_not_reported(string body) {
    var source = System(body);
    Assert.Empty(await AnalyzeAsync(source));
    AssertGeneratesARunnerThatCompiles(source);
  }

  [Fact]
  public async Task Every_direct_call_is_reported() {
    var diagnostics = await AnalyzeAsync(System("services.World.Destroy(entity); services.Commands.Playback();"));
    Assert.Equal(["services.Commands.Playback()", "services.World.Destroy(entity)"],
      diagnostics.Select(Text).Order(StringComparer.Ordinal), StringComparer.Ordinal);
    Assert.All(diagnostics, static diagnostic => Assert.Equal("ROXY0110", diagnostic.Id));
  }

  [Theory]
  [InlineData(
    "[System] public readonly partial struct S(Services services) : ISystem { public void Execute(ref Position p) { } public void Other() => services.World.Create(); }")]
  [InlineData(
    "public readonly struct NotASystem(Services services) { public void Execute() => services.World.Create(); }")]
  [InlineData("public static class Setup { public static void Execute(World world) => world.Create(); }")]
  [InlineData(
    "public static class Spawn { public static void Execute(EntityBlueprint blueprint) { blueprint.Create(); blueprint.CreateMany(2).Dispose(); } }")]
  public async Task Structural_call_outside_the_execute_of_a_system_is_not_reported(string source)
    => Assert.Empty(await AnalyzeAsync(source));

  [Fact]
  public async Task Invalid_system_reports_only_its_error() {
    const string SOURCE =
      "[System] public partial struct S(Services services) : ISystem { public void Execute(ref Position p) => services.World.Create(); }";
    Assert.Equal("ROXY0101", Assert.Single(await AnalyzeAsync(SOURCE)).Id);
  }

  private static string System(string body)
    => "[System] public readonly partial struct S(Services services) : ISystem { " +
       "public void Execute(Entity entity, ref Position p) { " + body + " } " +
       "private static void Helper(Services services, Entity entity) => services.World.Destroy(entity); }";

  private static Task<ImmutableArray<Diagnostic>> AnalyzeAsync(string source)
    => GeneratorHarness.AnalyzeAsync(GeneratorHarness.Compile(PREAMBLE + source),
      TestContext.Current.CancellationToken);

  private static void AssertGeneratesARunnerThatCompiles(string source) {
    var (output, result) = GeneratorHarness.RunGenerator(GeneratorHarness.Compile(PREAMBLE + source));
    Assert.Single(result.GeneratedTrees);
    Assert.Empty(GeneratorHarness.Errors(output));
  }

  private static string Text(Diagnostic diagnostic)
    => diagnostic.Location.SourceTree!.GetText(TestContext.Current.CancellationToken)
      .ToString(diagnostic.Location.SourceSpan);
}

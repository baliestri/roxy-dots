// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Microsoft.CodeAnalysis.CodeFixes;
using Roxy.Entities.CodeAnalysis.CodeFixes;
using Roxy.Entities.CodeAnalysis.Tests.Fixtures;
using Roxy.Entities.CodeAnalysis.Tests.Harness;
using static Roxy.Entities.CodeAnalysis.Tests.Fixtures.RecordSystems;

namespace Roxy.Entities.CodeAnalysis.Tests;

/// <summary>A <c>record struct</c> is accepted, diagnosed, and fixed under the same rules as a <c>struct</c>.</summary>
public sealed class RecordStructTests {
  private const string MODULE = "[Module] public partial struct GameModule;\n";
  private const string COMPONENT = "[Component] public struct P : IComponent { public float X; }\n";

  [Theory]
  [InlineData("[Component] public record struct Position(float X) : IComponent;",
    "RegisterComponent<global::Game.Position>")]
  [InlineData("[Component] public readonly record struct Position(float X) : IComponent;",
    "RegisterComponent<global::Game.Position>")]
  [InlineData("[Component] public record struct Position : IComponent { public float X; }",
    "RegisterComponent<global::Game.Position>")]
  [InlineData("[Component] public record struct Target(Entity Handle) : IComponent;",
    "MapEntityReferences<global::Game.Target>")]
  [InlineData("[Tag] public record struct Player : IComponent;", "RegisterTag<global::Game.Player>")]
  public async Task Component_or_tag_is_registered(string source, string expected)
    => await AssertGeneratedAsync(MODULE + source, expected);

  [Theory]
  [InlineData("[Module] public partial record struct GameModule;")]
  [InlineData("[Module] public readonly partial record struct GameModule;")]
  public async Task Module_is_generated(string source)
    => await AssertGeneratedAsync(source, "partial record struct GameModule : global::Roxy.Entities.IModule");

  [Theory]
  [InlineData(
    "[System] public readonly partial record struct Move : ISystem { public void Execute(ref P p) => p.X++; }")]
  [InlineData(
    "[System] public readonly partial record struct Move(float Speed) : ISystem { public void Execute(ref P p) => p.X += Speed; }")]
  [InlineData(
    "[System] [Parallel] public readonly partial record struct Move(float Speed) : ISystem { public void Execute(ref P p) => p.X += Speed; }")]
  [InlineData(
    "public partial record struct Outer { [System] public readonly partial record struct Move : ISystem { public void Execute(ref P p) => p.X++; } }")]
  public async Task System_is_generated(string source)
    => await AssertGeneratedAsync(COMPONENT + source,
      "partial record struct Move : global::Roxy.Entities.ISchedulable");

  [Fact]
  public void Generated_registration_and_runners_execute() {
    using var world = new RuntimeBuilder().AddModule<TestModule>().Build().CreateWorld();
    var entity = world.Create();
    world.Add(entity, new Charge(1));
    world.Add<Charging>(entity);
    var untagged = world.Create();
    world.Add(untagged, new Charge(1));

    ChargeSystem.Prepare(world).Run(new ChargeSystem(2));
    ParallelChargeSystem.Prepare(world).Run(new ParallelChargeSystem(3));

    using var read = world.Read();
    Assert.Equal(new Charge(6), read.Get<Charge>(entity));
    Assert.Equal(new Charge(1), read.Get<Charge>(untagged));
  }

  [Theory]
  [InlineData("[Component] public record struct A(float X);", "ROXY0001")]
  [InlineData("public record struct A(float X) : IComponent;", "ROXY0002")]
  [InlineData("[Component] public record struct A(string X) : IComponent;", "ROXY0004")]
  [InlineData("[Tag] public record struct A(float X) : IComponent;", "ROXY0005")]
  [InlineData("[System] public partial record struct A : ISystem { public void Execute(ref P p) => p.X++; }",
    "ROXY0101")]
  [InlineData("[Module] public record struct A;", "ROXY0201")]
  public async Task Invalid_declaration_is_reported(string source, string expected) {
    var diagnostics = await GeneratorHarness.AnalyzeAsync(GeneratorHarness.Compile(Game(COMPONENT + source)),
      TestContext.Current.CancellationToken);
    Assert.Equal(expected, Assert.Single(diagnostics).Id);
  }

  [Theory]
  [InlineData("[Component] public record struct A(float X);",
    "[Component] public record struct A(float X) : IComponent;",
    "ROXY0001", typeof(ImplementComponentCodeFix), "Roxy.ImplementIComponent")]
  [InlineData("public record struct A(float X) : IComponent;",
    "[Component]\npublic record struct A(float X) : IComponent;", "ROXY0002", typeof(MarkComponentCodeFix),
    "Roxy.MarkComponent")]
  [InlineData("[System] public record struct A { public void Execute() { } }",
    "[System] public readonly partial record struct A : ISystem { public void Execute() { } }", "ROXY0101",
    typeof(SystemShapeCodeFix), "Roxy.FixSystemShape")]
  [InlineData("[Module] record struct A;", "[Module] partial record struct A;", "ROXY0201",
    typeof(ModulePartialCodeFix), "Roxy.MakeModulePartial")]
  public async Task Code_fix_edits_the_declaration(string source, string expected, string id, Type provider,
    string key) {
    const string USINGS = "using Roxy.Entities;\n";
    var actual = await CodeFixHarness.ApplyAsync(USINGS + source + "\n", id,
      (CodeFixProvider)Activator.CreateInstance(provider)!, key, TestContext.Current.CancellationToken);
    Assert.Equal(USINGS + expected + "\n", actual);
  }

  private static string Game(string source)
    => "using Roxy.Entities;\nnamespace Game;\n" + source;

  private static async Task AssertGeneratedAsync(string source, string expected) {
    var compilation = GeneratorHarness.Compile(Game(source));
    Assert.Empty(await GeneratorHarness.AnalyzeAsync(compilation, TestContext.Current.CancellationToken)
      .ConfigureAwait(false));
    var (output, result) = GeneratorHarness.RunGenerator(compilation);
    Assert.Contains(expected, Assert.Single(result.GeneratedTrees).ToString(), StringComparison.Ordinal);
    Assert.Empty(GeneratorHarness.Errors(output));
  }
}

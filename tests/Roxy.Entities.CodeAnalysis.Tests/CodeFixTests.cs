// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Microsoft.CodeAnalysis.CodeFixes;
using Roxy.Entities.CodeAnalysis.CodeFixes;
using Roxy.Entities.CodeAnalysis.Tests.Harness;

namespace Roxy.Entities.CodeAnalysis.Tests;

/// <summary>
///   Applies each code fix and compares the whole resulting source, so a fix that touched anything besides the
///   declaration it targets, such as a method body or a comment, fails here.
/// </summary>
public sealed class CodeFixTests {
  private const string SYSTEM_KEY = "Roxy.FixSystemShape";
  private const string MODULE_KEY = "Roxy.MakeModulePartial";

  // Two systems to name in an order constraint, and the rest of the declaration of the system under test.
  private const string ORDERED =
    "[System] public readonly partial struct A : ISystem { public void Execute(ref Position p) { } }\n" +
    "[System] public readonly partial struct B : ISystem { public void Execute(ref Position p) { } }\n";

  private const string ORDERED_REST = " partial struct S : ISystem { public void Execute(ref Position p) { } }";

  [Theory]
  [InlineData("using Roxy.Entities;\n[Component] public struct Position { public float X; }\n",
    "using Roxy.Entities;\n[Component] public struct Position : IComponent { public float X; }\n")]
  [InlineData("using Roxy.Entities;\n[Tag]\npublic struct Player;\n",
    "using Roxy.Entities;\n[Tag]\npublic struct Player : IComponent;\n")]
  [InlineData("using Roxy.Entities;\n[Tag]\npublic struct Player\n{\n}\n",
    "using Roxy.Entities;\n[Tag]\npublic struct Player : IComponent\n{\n}\n")]
  [InlineData(
    "using Roxy.Entities;\n[Tag] public struct Player : System.IEquatable<Player> { public bool Equals(Player other) => true; }\n",
    "using Roxy.Entities;\n[Tag] public struct Player : System.IEquatable<Player>, IComponent { public bool Equals(Player other) => true; }\n")]
  [InlineData("[Roxy.Entities.Component] public struct Position { public float X; }\n",
    "[Roxy.Entities.Component] public struct Position : Roxy.Entities.IComponent { public float X; }\n")]
  public async Task Missing_interface_fix_adds_IComponent_to_the_base_list(string source, string expected) {
    var result = await ApplyAsync(source, "ROXY0001", new ImplementComponentCodeFix(), "Roxy.ImplementIComponent");
    Assert.Equal(expected, result);
    await AssertCleanAsync(result!);
  }

  [Fact]
  public async Task Missing_marker_fix_offers_only_Component_for_a_struct_with_data() {
    const string SOURCE = """
      using Roxy.Entities;

      namespace Game {
        /// <summary>Where the entity is.</summary>
        public struct Position : IComponent {
          public float X { get; set; }
        }
      }

      """;
    const string EXPECTED = """
      using Roxy.Entities;

      namespace Game {
        /// <summary>Where the entity is.</summary>
        [Component]
        public struct Position : IComponent {
          public float X { get; set; }
        }
      }

      """;
    Assert.Null(await ApplyAsync(SOURCE, "ROXY0002", new MarkComponentCodeFix(), "Roxy.MarkTag"));
    var result = await ApplyAsync(SOURCE, "ROXY0002", new MarkComponentCodeFix(), "Roxy.MarkComponent");
    Assert.Equal(EXPECTED, result);
    await AssertCleanAsync(result!);
  }

  [Fact]
  public async Task Missing_marker_fix_offers_only_Tag_for_a_struct_without_data() {
    const string SOURCE = "using Roxy.Entities;\npublic struct Player : IComponent { public static int Count; }\n";
    const string EXPECTED =
      "using Roxy.Entities;\n[Tag]\npublic struct Player : IComponent { public static int Count; }\n";
    Assert.Null(await ApplyAsync(SOURCE, "ROXY0002", new MarkComponentCodeFix(), "Roxy.MarkComponent"));
    var result = await ApplyAsync(SOURCE, "ROXY0002", new MarkComponentCodeFix(), "Roxy.MarkTag");
    Assert.Equal(EXPECTED, result);
    await AssertCleanAsync(result!);
  }

  [Fact]
  public async Task System_shape_fix_adds_everything_that_is_missing_including_partial_containers() {
    const string SOURCE = """
      using Roxy.Entities;

      [Component] public struct Position : IComponent { public float X; }

      public static class Outer {
        internal sealed class Inner {
          // Moves everything to the right.
          [System]
          public struct Move {
            public void Execute(ref Position position) {
              position.X += 1; // body stays as written
            }
          }
        }
      }

      """;
    const string EXPECTED = """
      using Roxy.Entities;

      [Component] public struct Position : IComponent { public float X; }

      public static partial class Outer {
        internal sealed partial class Inner {
          // Moves everything to the right.
          [System]
          public readonly partial struct Move : ISystem {
            public void Execute(ref Position position) {
              position.X += 1; // body stays as written
            }
          }
        }
      }

      """;
    var result = await ApplyAsync(SOURCE, "ROXY0101", new SystemShapeCodeFix(), SYSTEM_KEY);
    Assert.Equal(EXPECTED, result);
    await AssertCleanAsync(result!);
  }

  [Theory]
  [InlineData("[System] struct Move { public void Execute(ref Position p) { } }",
    "[System] readonly partial struct Move : ISystem { public void Execute(ref Position p) { } }")]
  [InlineData("[System] public partial struct Move : ISystem { public void Execute(ref Position p) { } }",
    "[System] public readonly partial struct Move : ISystem { public void Execute(ref Position p) { } }")]
  [InlineData("[System] public readonly struct Move : ISystem { public void Execute(ref Position p) { } }",
    "[System] public readonly partial struct Move : ISystem { public void Execute(ref Position p) { } }")]
  [InlineData("[System] public readonly partial struct Move { public void Execute(ref Position p) { } }",
    "[System] public readonly partial struct Move : ISystem { public void Execute(ref Position p) { } }")]
  [InlineData(
    "[System] public struct Move(float speed) { public void Execute(ref Position p) => p.X += speed; }",
    "[System] public readonly partial struct Move(float speed) : ISystem { public void Execute(ref Position p) => p.X += speed; }")]
  [InlineData(
    "[System] public struct Move { private readonly float _speed; public float Speed { get; init; } public void Execute(ref Position p) => p.X += _speed + Speed; }",
    "[System] public readonly partial struct Move : ISystem { private readonly float _speed; public float Speed { get; init; } public void Execute(ref Position p) => p.X += _speed + Speed; }")]
  public async Task System_shape_fix_adds_only_what_is_missing(string system, string expected) {
    var result = await ApplyAsync(Preamble(system), "ROXY0101", new SystemShapeCodeFix(), SYSTEM_KEY);
    Assert.Equal(Preamble(expected), result);
    await AssertCleanAsync(result!);
  }

  [Theory]
  [InlineData("[System] public struct Move { public float Speed; public void Execute(ref Position p) { } }",
    "[System] public partial struct Move : ISystem { public float Speed; public void Execute(ref Position p) { } }")]
  [InlineData(
    "[System] public struct Move { public float Speed { get; set; } public void Execute(ref Position p) { } }",
    "[System] public partial struct Move : ISystem { public float Speed { get; set; } public void Execute(ref Position p) { } }")]
  public async Task System_shape_fix_leaves_readonly_out_when_the_struct_has_mutable_state(string system,
    string expected) {
    var result = await ApplyAsync(Preamble(system), "ROXY0101", new SystemShapeCodeFix(), SYSTEM_KEY);
    Assert.Equal(Preamble(expected), result);
    // The fix did what is safe; the remaining error asks the author to decide about the mutable members.
    var diagnostics = await GeneratorHarness.AnalyzeAsync(GeneratorHarness.Compile(result!),
      TestContext.Current.CancellationToken);
    Assert.Equal("ROXY0101", Assert.Single(diagnostics).Id);
  }

  [Theory]
  [InlineData("[System] public struct Move<T> { public void Execute(ref Position p) { } }")]
  [InlineData("public class Outer<T> { [System] public struct Move { public void Execute(ref Position p) { } } }")]
  [InlineData(
    "[System] public partial struct Move : ISystem { public float Speed; public void Execute(ref Position p) { } }")]
  [InlineData("[System] file struct Move { public void Execute(ref Position p) { } }")]
  [InlineData("file class Outer { [System] public struct Move { public void Execute(ref Position p) { } } }")]
  public async Task System_shape_fix_is_not_offered_when_it_cannot_help(string system)
    => Assert.Null(await ApplyAsync(Preamble(system), "ROXY0101", new SystemShapeCodeFix(), SYSTEM_KEY));

  [Theory]
  [InlineData("using Roxy.Entities;\n[Module] public struct GameModule;\n",
    "using Roxy.Entities;\n[Module] public partial struct GameModule;\n")]
  [InlineData("using Roxy.Entities;\n[Module]\nstruct GameModule\n{\n}\n",
    "using Roxy.Entities;\n[Module]\npartial struct GameModule\n{\n}\n")]
  public async Task Module_fix_adds_partial(string source, string expected) {
    var result = await ApplyAsync(source, "ROXY0201", new ModulePartialCodeFix(), MODULE_KEY);
    Assert.Equal(expected, result);
    await AssertCleanAsync(result!);
  }

  [Theory]
  [InlineData("using Roxy.Entities;\npublic partial class Outer { [Module] public struct GameModule; }\n")]
  [InlineData("using Roxy.Entities;\n[Module] public struct GameModule<T>;\n")]
  [InlineData("using Roxy.Entities;\n[Module] file struct GameModule;\n")]
  public async Task Module_fix_is_not_offered_when_partial_alone_does_not_help(string source)
    => Assert.Null(await ApplyAsync(source, "ROXY0201", new ModulePartialCodeFix(), MODULE_KEY));

  [Theory]
  [InlineData("Roxy.PassByIn", "in Position p")]
  [InlineData("Roxy.PassByRef", "ref Position p")]
  public async Task Component_by_value_fix_offers_in_and_ref(string key, string parameter) {
    var source = Preamble(
      "[System] public readonly partial struct Move : ISystem { public void Execute(Entity e, Position p) { _ = p.X; } }");
    var expected = Preamble("[System] public readonly partial struct Move : ISystem { public void Execute(Entity e, " +
                            parameter + ") { _ = p.X; } }");
    var result = await ApplyAsync(source, "ROXY0104", new ParameterModifierCodeFix(), key);
    Assert.Equal(expected, result);
    await AssertCleanAsync(result!);
  }

  [Theory]
  [InlineData("[Input] Delta d", "[Input] in Delta d")]
  [InlineData("[Input]\n  Delta d", "[Input]\n  in Delta d")]
  [InlineData("[Input] ref Delta d", "[Input] in Delta d")]
  [InlineData("[Input] ref readonly Delta d", "[Input] in Delta d")]
  public async Task Input_fix_passes_the_input_by_in(string parameter, string expected) {
    const string DELTA = "public struct Delta { public float Seconds; }\n";
    var source = Preamble(DELTA +
                          "[System] public readonly partial struct Move : ISystem { public void Execute(ref Position p, " +
                          parameter + ") => p.X += d.Seconds; }");
    var result = await ApplyAsync(source, "ROXY0108", new ParameterModifierCodeFix(), "Roxy.InputByIn");
    Assert.Equal(source.Replace(parameter, expected, StringComparison.Ordinal), result);
    await AssertCleanAsync(result!);
  }

  [Theory]
  [InlineData("[Input] string d")]
  [InlineData("[Input] in string d")]
  public async Task Input_fix_is_not_offered_for_a_managed_input(string parameter) {
    var source = Preamble(
      "[System] public readonly partial struct Move : ISystem { public void Execute(ref Position p, " + parameter +
      ") { } }");
    Assert.Null(await ApplyAsync(source, "ROXY0108", new ParameterModifierCodeFix(), "Roxy.InputByIn"));
  }

  [Fact]
  public async Task Input_fix_is_not_offered_for_an_input_less_accessible_than_the_system() {
    var source = Preamble(
      "internal struct Delta { public float Seconds; }\n[System] public readonly partial struct Move : ISystem { internal void Execute(ref Position p, [Input] Delta d) => p.X += d.Seconds; }");
    Assert.Null(await ApplyAsync(source, "ROXY0108", new ParameterModifierCodeFix(), "Roxy.InputByIn"));
  }

  [Theory]
  [InlineData("[System]\n[WithAll<Position>]\npublic readonly", "[System]\npublic readonly")]
  [InlineData("[WithAll<Position>]\n[System]\npublic readonly", "[System]\npublic readonly")]
  [InlineData("// Moves.\n[WithAll<Position>]\n[System]\npublic readonly", "// Moves.\n[System]\npublic readonly")]
  [InlineData("[System] [WithAll<Position>] public readonly", "[System] public readonly")]
  [InlineData("[System][WithAll<Position>] public readonly", "[System] public readonly")]
  [InlineData("[WithAll<Position>][System] public readonly", "[System] public readonly")]
  [InlineData("[System, WithAll<Position>] public readonly", "[System] public readonly")]
  [InlineData("[WithAll<Position>, System] public readonly", "[System] public readonly")]
  [InlineData("[System, WithAll<Position>, WithNone<Player>] public readonly",
    "[System, WithNone<Player>] public readonly")]
  public async Task Redundant_filter_fix_removes_only_that_attribute(string header, string expected) {
    const string REST = " partial struct Move : ISystem { public void Execute(ref Position p) { } }";
    const string PLAYER = "[Tag] public struct Player : IComponent;\n";
    var result = await ApplyAsync(Preamble(PLAYER + header + REST), "ROXY0112", new RedundantFilterCodeFix(),
      "Roxy.RemoveRedundantFilter");
    Assert.Equal(Preamble(PLAYER + expected + REST), result);
    await AssertCleanAsync(result!);
  }

  [Fact]
  public async Task Fix_all_applies_one_fix_to_every_occurrence_in_the_document() {
    const string SOURCE = """
      using Roxy.Entities;
      [Component] public struct Position : IComponent { public float X; }
      [Component] public struct Velocity : IComponent { public float X; }
      [System] public readonly partial struct A : ISystem { public void Execute(Position p, Velocity v) { } }
      [System] public readonly partial struct B : ISystem { public void Execute(Position p) { } }

      """;
    const string EXPECTED = """
      using Roxy.Entities;
      [Component] public struct Position : IComponent { public float X; }
      [Component] public struct Velocity : IComponent { public float X; }
      [System] public readonly partial struct A : ISystem { public void Execute(in Position p, in Velocity v) { } }
      [System] public readonly partial struct B : ISystem { public void Execute(in Position p) { } }

      """;
    var result = await CodeFixHarness.FixAllAsync(SOURCE, "ROXY0104", new ParameterModifierCodeFix(),
      "Roxy.PassByIn", TestContext.Current.CancellationToken);
    Assert.Equal(EXPECTED, result);
    await AssertCleanAsync(result);
  }

  [Fact]
  public async Task Fix_all_reshapes_every_system_and_its_containers_once() {
    const string SOURCE = """
      using Roxy.Entities;
      [Component] public struct Position : IComponent { public float X; }
      public class Outer {
        [System] public struct A { public void Execute(ref Position p) { } }
        [System] public struct B { public void Execute(ref Position p) { } }
      }

      """;
    const string EXPECTED = """
      using Roxy.Entities;
      [Component] public struct Position : IComponent { public float X; }
      public partial class Outer {
        [System] public readonly partial struct A : ISystem { public void Execute(ref Position p) { } }
        [System] public readonly partial struct B : ISystem { public void Execute(ref Position p) { } }
      }

      """;
    var result = await CodeFixHarness.FixAllAsync(SOURCE, "ROXY0101", new SystemShapeCodeFix(), SYSTEM_KEY,
      TestContext.Current.CancellationToken);
    Assert.Equal(EXPECTED, result);
    await AssertCleanAsync(result);
  }

  [Fact]
  public void Every_provider_is_exported_for_csharp_and_supports_fix_all() {
    Assert.NotEmpty(CodeFixHarness.ProviderTypes);
    foreach (var type in CodeFixHarness.ProviderTypes) {
      Assert.True(CodeFixHarness.IsExported(type), $"{type.Name} must be exported for C#.");
      Assert.NotNull(((CodeFixProvider)Activator.CreateInstance(type)!).GetFixAllProvider());
    }
  }

  [Theory]
  [InlineData("[Resource] Gravity g", "Roxy.ResourceByIn", "[Resource] in Gravity g")]
  [InlineData("[Resource] Gravity g", "Roxy.ResourceByRef", "[Resource] ref Gravity g")]
  [InlineData("[Resource] ref readonly Gravity g", "Roxy.ResourceByIn", "[Resource] in Gravity g")]
  [InlineData("[Resource] ref readonly Gravity g", "Roxy.ResourceByRef", "[Resource] ref Gravity g")]
  [InlineData("[Resource]\n  Gravity g", "Roxy.ResourceByIn", "[Resource]\n  in Gravity g")]
  public async Task Resource_fix_passes_the_resource_by_in_or_by_ref(string parameter, string key,
    string expected) {
    var source = ResourceSystem(parameter);
    var result = await ApplyAsync(source, "ROXY0113", new ParameterModifierCodeFix(), key);
    Assert.Equal(source.Replace(parameter, expected, StringComparison.Ordinal), result);
    await AssertCleanAsync(result!);
  }

  [Theory]
  [InlineData("[Resource] in string g")]
  [InlineData("[Resource] string g")]
  [InlineData("[Resource][Input] in Gravity g")]
  [InlineData("[Resource][Input] Gravity g")]
  public async Task Resource_fix_is_not_offered_when_the_modifier_alone_does_not_help(string parameter) {
    var source = ResourceSystem(parameter).Replace("p.X += g.Y", "p.X += 1", StringComparison.Ordinal);
    Assert.Null(await ApplyAsync(source, "ROXY0113", new ParameterModifierCodeFix(), "Roxy.ResourceByIn"));
    Assert.Null(await ApplyAsync(source, "ROXY0113", new ParameterModifierCodeFix(), "Roxy.ResourceByRef"));
  }

  [Fact]
  public async Task Fix_all_passes_every_resource_by_in() {
    const string GRAVITY = "public struct Gravity { public float Y; }\n";
    var source = Preamble(GRAVITY +
                          "[System] public readonly partial struct A : ISystem { public void Execute(ref Position p, [Resource] Gravity g) { } }\n" +
                          "[System] public readonly partial struct B : ISystem { public void Execute(ref Position p, [Resource] Gravity g) { } }");
    var result = await CodeFixHarness.FixAllAsync(source, "ROXY0113", new ParameterModifierCodeFix(),
      "Roxy.ResourceByIn", TestContext.Current.CancellationToken);
    Assert.Equal(source.Replace("[Resource] Gravity", "[Resource] in Gravity", StringComparison.Ordinal), result);
    await AssertCleanAsync(result);
  }

  [Theory]
  [InlineData("[System]\n[RunAfter<S>]\npublic readonly", "[System]\npublic readonly")]
  [InlineData("// Orders.\n[RunAfter<S>]\n[System]\npublic readonly", "// Orders.\n[System]\npublic readonly")]
  [InlineData("[System][RunBefore<S>] public readonly", "[System] public readonly")]
  [InlineData("[RunBefore<S>, System] public readonly", "[System] public readonly")]
  [InlineData("[System, RunAfter<A>, RunBefore<S>] public readonly", "[System, RunAfter<A>] public readonly")]
  public async Task Self_order_fix_removes_only_that_attribute(string header, string expected) {
    var result = await ApplyAsync(Preamble(ORDERED + header + ORDERED_REST), "ROXY0118",
      new OrderConstraintCodeFix(), "Roxy.RemoveSelfOrder");
    Assert.Equal(Preamble(ORDERED + expected + ORDERED_REST), result);
    await AssertCleanAsync(result!);
  }

  [Theory]
  // The first occurrence stays; the repetition goes, wherever it is.
  [InlineData("[System]\n[RunAfter<A>]\n[RunAfter<A>]\npublic readonly", "[System]\n[RunAfter<A>]\npublic readonly")]
  [InlineData("[RunAfter<A>]\n[System]\n[RunAfter<A>]\npublic readonly", "[RunAfter<A>]\n[System]\npublic readonly")]
  [InlineData("[System, RunAfter<A>, RunAfter<A>] public readonly", "[System, RunAfter<A>] public readonly")]
  [InlineData("[RunAfter<A>][System][RunAfter<A>] public readonly", "[RunAfter<A>][System] public readonly")]
  [InlineData("[RunBefore<A>, RunAfter<B>, RunBefore<A>, System] public readonly",
    "[RunBefore<A>, RunAfter<B>, System] public readonly")]
  public async Task Repeated_order_fix_removes_the_repetition_and_keeps_the_first(string header, string expected) {
    var result = await ApplyAsync(Preamble(ORDERED + header + ORDERED_REST), "ROXY0120",
      new OrderConstraintCodeFix(), "Roxy.RemoveRepeatedOrder");
    Assert.Equal(Preamble(ORDERED + expected + ORDERED_REST), result);
    await AssertCleanAsync(result!);
  }

  [Fact]
  public async Task Order_fixes_are_offered_under_their_own_keys_only() {
    var self = Preamble(ORDERED + "[System][RunAfter<S>] public readonly" + ORDERED_REST);
    Assert.Null(await ApplyAsync(self, "ROXY0118", new OrderConstraintCodeFix(), "Roxy.RemoveRepeatedOrder"));
    var repeated = Preamble(ORDERED + "[System][RunAfter<A>][RunAfter<A>] public readonly" + ORDERED_REST);
    Assert.Null(await ApplyAsync(repeated, "ROXY0120", new OrderConstraintCodeFix(), "Roxy.RemoveSelfOrder"));
  }

  [Fact]
  public async Task Fix_all_removes_every_repeated_constraint_of_the_document() {
    var source = Preamble(ORDERED +
                          "[System]\n[RunAfter<A>]\n[RunAfter<A>]\npublic readonly partial struct S : ISystem { public void Execute(ref Position p) { } }\n" +
                          "[System]\n[RunBefore<B>]\n[RunAfter<A>]\n[RunBefore<B>]\npublic readonly partial struct T : ISystem { public void Execute(ref Position p) { } }");
    var expected = Preamble(ORDERED +
                            "[System]\n[RunAfter<A>]\npublic readonly partial struct S : ISystem { public void Execute(ref Position p) { } }\n" +
                            "[System]\n[RunBefore<B>]\n[RunAfter<A>]\npublic readonly partial struct T : ISystem { public void Execute(ref Position p) { } }");
    var result = await CodeFixHarness.FixAllAsync(source, "ROXY0120", new OrderConstraintCodeFix(),
      "Roxy.RemoveRepeatedOrder", TestContext.Current.CancellationToken);
    Assert.Equal(expected, result);
    await AssertCleanAsync(result);
  }

  private static string ResourceSystem(string parameter)
    => Preamble("public struct Gravity { public float Y; }\n" +
                "[System] public readonly partial struct Fall : ISystem { public void Execute(ref Position p, " +
                parameter + ") => p.X += g.Y; }");

  [Theory]
  [InlineData("[Parallel] public struct Plain { }", "public struct Plain { }")]
  [InlineData("[Parallel]\npublic struct Plain { }", "public struct Plain { }")]
  [InlineData("[System.Serializable, Parallel] public struct Plain { }",
    "[System.Serializable] public struct Plain { }")]
  [InlineData("[Parallel][System.Serializable] public struct Plain { }",
    "[System.Serializable] public struct Plain { }")]
  public async Task Parallel_fix_removes_only_the_mark_that_has_no_effect(string source, string expected) {
    var result = await ApplyAsync(Preamble(source), "ROXY0125", new ParallelMarkCodeFix(), "Roxy.RemoveParallel");
    Assert.Equal(Preamble(expected), result);
    await AssertCleanAsync(result!);
  }

  [Fact]
  public async Task Fix_all_removes_every_mark_that_has_no_effect_and_keeps_the_ones_on_systems() {
    const string SYSTEM =
      "[System]\n[Parallel]\npublic readonly partial struct S : ISystem { public void Execute(ref Position p) { } }\n";
    var source = Preamble(SYSTEM + "[Parallel]\npublic struct First { }\n[Parallel]\npublic struct Second { }");
    var expected = Preamble(SYSTEM + "public struct First { }\npublic struct Second { }");
    var result = await CodeFixHarness.FixAllAsync(source, "ROXY0125", new ParallelMarkCodeFix(),
      "Roxy.RemoveParallel", TestContext.Current.CancellationToken);
    Assert.Equal(expected, result);
    await AssertCleanAsync(result);
  }

  private static string Preamble(string source)
    => "using Roxy.Entities;\n[Component] public struct Position : IComponent { public float X; }\n" + source +
       "\n";

  private static Task<string?> ApplyAsync(string source, string id, CodeFixProvider provider, string key)
    => CodeFixHarness.ApplyAsync(source, id, provider, key, TestContext.Current.CancellationToken);

  // After a fix the source has no ROXY diagnostic left and compiles together with what is generated for it.
  private static async Task AssertCleanAsync(string source) {
    var compilation = GeneratorHarness.Compile(source);
    var diagnostics = await GeneratorHarness.AnalyzeAsync(compilation, TestContext.Current.CancellationToken)
      .ConfigureAwait(false);
    Assert.Empty(diagnostics);
    Assert.Empty(GeneratorHarness.Errors(GeneratorHarness.RunGenerator(compilation).Output));
  }
}

// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under zlib license.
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
  public async Task Module_fix_is_not_offered_when_partial_alone_does_not_help(string source)
    => Assert.Null(await ApplyAsync(source, "ROXY0201", new ModulePartialCodeFix(), MODULE_KEY));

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

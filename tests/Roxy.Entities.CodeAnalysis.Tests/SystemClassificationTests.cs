// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Microsoft.CodeAnalysis;
using Roxy.Entities.CodeAnalysis.Classification;
using Roxy.Entities.CodeAnalysis.Models;
using Roxy.Entities.CodeAnalysis.Tests.Harness;

namespace Roxy.Entities.CodeAnalysis.Tests;

/// <summary>Exercises the pure system classification shared by the generator and the analyzers.</summary>
public sealed class SystemClassificationTests {
  private const string PREAMBLE = """
    using Roxy.Entities;
    [Component] public struct Position : IComponent { public float X; }
    [Component] public struct Velocity : IComponent { public float X; }
    [Tag] public struct Player : IComponent;
    [Tag] public struct Frozen : IComponent;
    public struct Delta { public float Value; }

    """;

  [Theory]
  [InlineData("[System] public partial struct S : ISystem { public void Execute(ref Position p) { } }", "ROXY0101",
    "S")]
  [InlineData("[System] public readonly struct S : ISystem { public void Execute(ref Position p) { } }", "ROXY0101",
    "S")]
  [InlineData("[System] public readonly partial struct S { public void Execute(ref Position p) { } }", "ROXY0101",
    "S")]
  [InlineData("[System] public readonly partial struct S<T> : ISystem { public void Execute(ref Position p) { } }",
    "ROXY0101", "S")]
  [InlineData(
    "public class Outer { [System] public readonly partial struct S : ISystem { public void Execute(ref Position p) { } } }",
    "ROXY0101", "S")]
  [InlineData("[System] public readonly partial struct S : ISystem;", "ROXY0102", "S")]
  [InlineData(
    "[System] public readonly partial struct S : ISystem { public void Execute(ref Position p) { } public void Execute(in Velocity v) { } }",
    "ROXY0102", "S")]
  [InlineData("[System] public readonly partial struct S : ISystem { public static void Execute(ref Position p) { } }",
    "ROXY0103", "Execute")]
  [InlineData("[System] public readonly partial struct S : ISystem { public void Execute<T>(ref Position p) { } }",
    "ROXY0103", "Execute")]
  [InlineData("[System] public readonly partial struct S : ISystem { public int Execute(ref Position p) => 0; }",
    "ROXY0103", "Execute")]
  [InlineData("[System] public readonly partial struct S : ISystem { public void Execute(Position p) { } }",
    "ROXY0104", "p")]
  [InlineData(
    "[System] public readonly partial struct S : ISystem { public void Execute(ref Position a, in Position b) { } }",
    "ROXY0105", "b")]
  [InlineData("[System] public readonly partial struct S : ISystem { public void Execute(in Player p) { } }",
    "ROXY0106", "p")]
  [InlineData(
    "[System][WithNone<Position>] public readonly partial struct S : ISystem { public void Execute(ref Position p) { } }",
    "ROXY0107", "p")]
  [InlineData(
    "[System] public readonly partial struct S : ISystem { public void Execute(ref Position p, [Input] Delta d) { } }",
    "ROXY0108", "d")]
  [InlineData(
    "[System] public readonly partial struct S : ISystem { public void Execute(ref Position p, [Input] in string d) { } }",
    "ROXY0108", "d")]
  [InlineData(
    "[System] public readonly partial struct S : ISystem { public void Execute(ref Position p, World w) { } }",
    "ROXY0109", "w")]
  [InlineData("[System] public readonly partial struct S : ISystem { public void Execute(ref Entity e) { } }",
    "ROXY0109", "e")]
  [InlineData("[System] public readonly partial struct S : ISystem { public void Execute(Entity a, Entity b) { } }",
    "ROXY0109", "b")]
  [InlineData(
    "[System] public readonly partial struct S : ISystem { public void Execute(out Position p) { p = default; } }",
    "ROXY0109", "p")]
  public void Invalid_system_yields_its_violation_at_the_offending_symbol_and_no_model(string source, string id,
    string subject) {
    var classification = Classify(source);
    Assert.Null(classification.Model);
    var violation = Assert.Single(classification.Violations);
    Assert.Equal(id, violation.Id);
    Assert.Equal(subject, violation.Subject);
    Assert.Equal(subject, violation.Location.SourceTree!.GetText(TestContext.Current.CancellationToken)
      .ToString(violation.Location.SourceSpan));
  }

  [Fact]
  public void Every_invalid_parameter_is_reported_not_only_the_first() {
    var classification = Classify(
      "[System] public readonly partial struct S : ISystem { public void Execute(Position a, in Player b, World c) { } }");
    Assert.Null(classification.Model);
    Assert.Equal(["ROXY0104", "ROXY0106", "ROXY0109"], classification.Violations.Select(static v => v.Id),
      StringComparer.Ordinal);
  }

  [Fact]
  public void Invalid_component_in_the_signature_blocks_generation_without_a_second_error() {
    var classification = Classify("""
      [Component] public struct Managed : IComponent { public string? Name; }
      [System] public readonly partial struct S : ISystem { public void Execute(ref Managed m) { } }
      """);
    Assert.Null(classification.Model);
    Assert.Empty(classification.Violations);
  }

  [Fact]
  public void Type_without_the_marker_is_not_a_system() {
    var classification = Classify("public readonly partial struct S : ISystem { public void Execute(int x) { } }");
    Assert.Null(classification.Model);
    Assert.Empty(classification.Violations);
  }

  [Fact]
  public void Valid_system_yields_ordered_parameters_sorted_filters_and_containers() {
    var compilation = GeneratorHarness.Compile(PREAMBLE + """
    namespace Game {
      public static partial class Outer {
        public partial record Inner {
          [System] [WithNone<Frozen>] [WithAll<Player>] [WithAny<Velocity>] [WithAny<Position>]
          internal readonly partial struct Move : ISystem {
            public void Execute(in Entity entity, ref Position position, in Velocity velocity,
              [Input] in Delta delta, [Input] in Position origin) { }
            private void Helper() { }
          }
        }
      }
    }
    """);
    var type = Assert.Single(compilation
      .GetSymbolsWithName("Move", SymbolFilter.Type, TestContext.Current.CancellationToken).OfType<INamedTypeSymbol>());
    var classification = SystemClassifier.Classify(type, TestContext.Current.CancellationToken);
    Assert.Empty(classification.Violations);
    var model = classification.Model!;
    Assert.Equal("Game", model.Namespace);
    Assert.Equal("Move", model.Name);
    Assert.Equal("Game.Outer.Inner.Move", model.HintName);
    Assert.Equal(["partial class Outer", "partial record Inner"], model.Containers, StringComparer.Ordinal);
    Assert.Equal([
      new ParameterModel(ParameterKind.EntityByReference, "global::Roxy.Entities.Entity", "entity"),
      new ParameterModel(ParameterKind.WriteColumn, "global::Position", "position"),
      new ParameterModel(ParameterKind.ReadColumn, "global::Velocity", "velocity"),
      new ParameterModel(ParameterKind.Input, "global::Delta", "delta"),
      new ParameterModel(ParameterKind.Input, "global::Position", "origin")
    ], model.Parameters);
    Assert.Equal(["global::Player"], model.All, StringComparer.Ordinal);
    Assert.Equal(["global::Position", "global::Velocity"], model.Any, StringComparer.Ordinal);
    Assert.Equal(["global::Frozen"], model.None, StringComparer.Ordinal);
  }

  [Fact]
  public void Models_of_identical_declarations_are_equal_by_value() {
    const string SOURCE =
      "[System][WithAll<Player>] public readonly partial struct S : ISystem { public void Execute(Entity e, ref Position p) { } }";
    Assert.Equal(Classify(SOURCE).Model, Classify(SOURCE).Model);
    Assert.NotEqual(Classify(SOURCE).Model, Classify(SOURCE.Replace("ref Position", "in Position",
      StringComparison.Ordinal)).Model);
  }

  private static SystemClassification Classify(string source) {
    var compilation = GeneratorHarness.Compile(PREAMBLE + source);
    var type = Assert.Single(compilation
      .GetSymbolsWithName("S", SymbolFilter.Type, TestContext.Current.CancellationToken).OfType<INamedTypeSymbol>());
    return SystemClassifier.Classify(type, TestContext.Current.CancellationToken);
  }
}

// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Collections.Immutable;
using System.Globalization;
using Microsoft.CodeAnalysis;
using Roxy.Entities.CodeAnalysis.Tests.Harness;

namespace Roxy.Entities.CodeAnalysis.Tests;

/// <summary>Exercises the size rules and the redundant filter suggestion, including what must stay silent.</summary>
public sealed class AdvisoryTests {
  private const string PREAMBLE = """
    using Roxy.Entities;
    [Component] public struct Position : IComponent { public float X; }
    [Tag] public struct Player : IComponent;

    """;

  [Theory]
  [InlineData(16368, false)]
  [InlineData(16369, true)]
  public async Task Component_is_an_error_only_above_the_chunk_limit(int bytes, bool reported) {
    var source = $"[Component] public unsafe struct Big : IComponent {{ public fixed byte Data[{bytes}]; }}";
    var diagnostics = await AnalyzeAsync(source);
    if (!reported) {
      Assert.Empty(diagnostics);
      return;
    }

    var diagnostic = Assert.Single(diagnostics);
    Assert.Equal("ROXY0007", diagnostic.Id);
    Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
    Assert.Equal("Big", Text(diagnostic));
    Assert.Contains("'Big'", diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
  }

  [Fact]
  public async Task Oversized_component_is_left_out_of_the_module_and_of_runners() {
    const string SOURCE = """
      [Module] public partial struct M;
      [Component] public unsafe struct Big : IComponent { public fixed long Data[4096]; }
      [System] public readonly partial struct S : ISystem { public void Execute(ref Big big) { } }
      """;
    Assert.Equal("ROXY0007", Assert.Single(await AnalyzeAsync(SOURCE)).Id);
    var text = Assert.Single(Generate(SOURCE)).ToString();
    Assert.Contains("global::Position", text, StringComparison.Ordinal);
    Assert.DoesNotContain("Big", text, StringComparison.Ordinal);
  }

  [Fact]
  public async Task Oversized_tag_reports_only_the_tag_rule() {
    const string SOURCE = "[Tag] public unsafe struct Big : IComponent { public fixed byte Data[20000]; }";
    Assert.Equal("ROXY0005", Assert.Single(await AnalyzeAsync(SOURCE)).Id);
  }

  [Theory]
  [InlineData(1024, false)]
  [InlineData(1025, true)]
  public async Task Input_is_a_warning_only_above_the_limit_and_still_generates(int bytes, bool reported) {
    var source = $"public unsafe struct Blob {{ public fixed byte Data[{bytes}]; }} " +
                 "[System] public readonly partial struct S : ISystem { public void Execute(ref Position p, [Input] in Blob blob) { } }";
    var diagnostics = await AnalyzeAsync(source);
    // An advisory never blocks generation.
    Assert.Single(Generate(source));
    if (!reported) {
      Assert.Empty(diagnostics);
      return;
    }

    var diagnostic = Assert.Single(diagnostics);
    Assert.Equal("ROXY0111", diagnostic.Id);
    Assert.Equal(DiagnosticSeverity.Warning, diagnostic.Severity);
    Assert.Equal("blob", Text(diagnostic));
    Assert.Contains("'blob'", diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
  }

  [Theory]
  [InlineData("public struct Value<T> where T : unmanaged { public T A; public T B; }", "Value<long>")]
  [InlineData("", "System.Numerics.Matrix4x4")]
  [InlineData("", "Position")]
  public async Task Input_of_unknown_or_small_size_is_not_reported(string declaration, string inputType) {
    var source = declaration +
                 " [System] public readonly partial struct S : ISystem { public void Execute(ref Position p, [Input] in " +
                 inputType + " value) { } }";
    Assert.Empty(await AnalyzeAsync(source));
  }

  [Fact]
  public async Task Large_input_on_an_invalid_system_reports_only_the_error() {
    const string SOURCE = "public unsafe struct Blob { public fixed byte Data[4096]; } " +
                          "[System] public readonly partial struct S : ISystem { public void Execute(Position p, [Input] in Blob blob) { } }";
    Assert.Equal("ROXY0104", Assert.Single(await AnalyzeAsync(SOURCE)).Id);
  }

  [Fact]
  public async Task Redundant_filter_is_a_suggestion_at_the_attribute_and_still_generates() {
    const string SOURCE =
      "[System][WithAll<Position>][WithAll<Player>] public readonly partial struct S : ISystem { public void Execute(ref Position p) { } }";
    var diagnostic = Assert.Single(await AnalyzeAsync(SOURCE));
    Assert.Equal("ROXY0112", diagnostic.Id);
    Assert.Equal(DiagnosticSeverity.Info, diagnostic.Severity);
    Assert.Equal("WithAll<Position>", Text(diagnostic));
    Assert.Contains("Position", diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
    Assert.Single(Generate(SOURCE));
  }

  [Theory]
  [InlineData("[WithAny<Position>]", "ref Position p")]
  [InlineData("[WithAll<Player>]", "ref Position p")]
  [InlineData("[WithAll<Position>]", "Entity entity, [Input] in Position p")]
  public async Task Filter_that_does_not_repeat_a_column_is_not_reported(string filter, string parameters) {
    var source = "[System]" + filter + " public readonly partial struct S : ISystem { public void Execute(" +
                 parameters + ") { } }";
    Assert.Empty(await AnalyzeAsync(source));
  }

  private static Task<ImmutableArray<Diagnostic>> AnalyzeAsync(string source)
    => GeneratorHarness.AnalyzeAsync(GeneratorHarness.Compile(PREAMBLE + source),
      TestContext.Current.CancellationToken);

  private static ImmutableArray<SyntaxTree> Generate(string source)
    => GeneratorHarness.RunGenerator(GeneratorHarness.Compile(PREAMBLE + source)).Result.GeneratedTrees;

  private static string Text(Diagnostic diagnostic)
    => diagnostic.Location.SourceTree!.GetText(TestContext.Current.CancellationToken)
      .ToString(diagnostic.Location.SourceSpan);
}

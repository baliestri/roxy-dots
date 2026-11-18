// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Globalization;
using Microsoft.CodeAnalysis;
using Roxy.Entities.CodeAnalysis.Classification;
using Roxy.Entities.CodeAnalysis.Models;
using Roxy.Entities.CodeAnalysis.Tests.Harness;

namespace Roxy.Entities.CodeAnalysis.Tests;

/// <summary>Exercises how a <c>[Resource]</c> parameter is classified, reported, and emitted.</summary>
public sealed class ResourceDiagnosticTests {
  private const string PREAMBLE = """
    using Roxy.Entities;
    [Component] public struct Position : IComponent { public float X; }
    public struct Gravity { public float Y; }
    public struct Stats { public long Rows; }
    public unsafe struct Huge { public fixed byte Data[4096]; }

    """;

  public static TheoryData<string, string, string> InvalidCases
    => new() {
      { "ROXY0113", "ref Position p, [Resource] Gravity g", "g" },
      { "ROXY0113", "ref Position p, [Resource] out Gravity g", "g" },
      { "ROXY0113", "ref Position p, [Resource] ref readonly Gravity g", "g" },
      { "ROXY0113", "ref Position p, [Resource] in string g", "g" },
      { "ROXY0113", "ref Position p, [Resource][Input] in Gravity g", "g" },
      { "ROXY0114", "ref Position p, [Resource] in Gravity a, [Resource] ref Gravity b", "b" }
    };

  [Theory]
  [MemberData(nameof(InvalidCases))]
  public async Task Invalid_resource_parameter_reports_its_error_and_generates_no_runner(string id,
    string parameters, string locationText) {
    var token = TestContext.Current.CancellationToken;
    var compilation = GeneratorHarness.Compile(PREAMBLE + System(parameters, parameters.Contains("out ",
      StringComparison.Ordinal)
      ? "g = default;"
      : string.Empty));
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

  [Fact]
  public async Task Every_repeated_resource_parameter_is_reported() {
    var compilation = GeneratorHarness.Compile(PREAMBLE +
                                               System(
                                                 "[Resource] in Gravity a, [Resource] in Gravity b, [Resource] in Gravity c"));
    var token = TestContext.Current.CancellationToken;
    var diagnostics = await GeneratorHarness.AnalyzeAsync(compilation, token);
    Assert.All(diagnostics, static diagnostic => Assert.Equal("ROXY0114", diagnostic.Id));
    Assert.Equal(["b", "c"], diagnostics
      .Select(diagnostic => diagnostic.Location.SourceTree!.GetText(token).ToString(diagnostic.Location.SourceSpan))
      .Order(StringComparer.Ordinal), StringComparer.Ordinal);
  }

  [Theory]
  [InlineData("ref Position p, [Resource] in Gravity g")]
  [InlineData("ref Position p, [Resource] ref Gravity g")]
  [InlineData("[Resource] ref Stats s")]
  // The same type may be a column, an input, and a resource: they are different storages.
  [InlineData("ref Position p, [Resource] in Position origin, [Input] in Position offset")]
  [InlineData("in Position p, [Input] in Gravity step, [Resource] in Gravity g, [Resource] ref Stats s, Entity e")]
  // A resource is passed by reference and never copied, so its size is no concern.
  [InlineData("ref Position p, [Resource] in Huge h")]
  [InlineData("ref Position p, [Resource] in Entity e")]
  public async Task Valid_resource_parameters_report_nothing_and_generate_a_runner_that_compiles(string parameters) {
    var compilation = GeneratorHarness.Compile(PREAMBLE + System(parameters));
    Assert.Empty(await GeneratorHarness.AnalyzeAsync(compilation, TestContext.Current.CancellationToken));
    var (output, result) = GeneratorHarness.RunGenerator(compilation);
    Assert.Single(result.GeneratedTrees);
    Assert.Empty(GeneratorHarness.Errors(output));
  }

  [Fact]
  public void Resources_are_classified_by_their_modifier_and_keep_their_position() {
    var type = GeneratorHarness.Compile(PREAMBLE +
                                        System("[Resource] ref Stats s, in Position p, [Resource] in Gravity g"))
      .GetTypeByMetadataName("S")!;
    var model = SystemClassifier.Classify(type, TestContext.Current.CancellationToken).Model!;
    Assert.Equal([ParameterKind.WriteResource, ParameterKind.ReadColumn, ParameterKind.ReadResource],
      model.Parameters.Select(static parameter => parameter.Kind));
    Assert.Equal(["global::Stats", "global::Position", "global::Gravity"],
      model.Parameters.Select(static parameter => parameter.TypeName), StringComparer.Ordinal);
  }

  [Theory]
  [InlineData("in Position p, [Resource] in Gravity g", "__query.Read()", "ref readonly var __resource0",
    "Resource")]
  [InlineData("in Position p, [Resource] ref Gravity g", "__query.Write()", "ref var __resource0", "Resource")]
  // A write scope borrows a resource it only reads as a read, so systems that only read it can run together.
  [InlineData("ref Position p, [Resource] in Gravity g", "__query.Write()", "ref readonly var __resource0",
    "ReadResource")]
  public void Runner_resolves_each_resource_once_before_the_chunk_loop(string parameters, string scope,
    string declaration, string accessor) {
    var compilation = GeneratorHarness.Compile(PREAMBLE + System(parameters));
    var text = Assert.Single(GeneratorHarness.RunGenerator(compilation).Result.GeneratedTrees).ToString();
    Assert.Contains(scope, text, StringComparison.Ordinal);
    var resolution = text.IndexOf(declaration + " = ref __scope." + accessor + "<global::Gravity>();",
      StringComparison.Ordinal);
    Assert.True(resolution >= 0, text);
    Assert.True(resolution < text.IndexOf("foreach (var __chunk", StringComparison.Ordinal), text);
    // The resource is no argument of Run and takes no part in the query.
    Assert.Contains("public void Run(in S system)", text, StringComparison.Ordinal);
    foreach (var term in new[] { "Read", "Write", "All", "Any", "None" })
      Assert.DoesNotContain("." + term + "<global::Gravity>()", text, StringComparison.Ordinal);
  }

  private static string System(string parameters, string body = "")
    => "[System] public readonly partial struct S : ISystem { public void Execute(" + parameters + ") { " + body +
       " } }";
}

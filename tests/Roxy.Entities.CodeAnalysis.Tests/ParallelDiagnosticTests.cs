// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Globalization;
using Microsoft.CodeAnalysis;
using Roxy.Entities.CodeAnalysis.Diagnostics;
using Roxy.Entities.CodeAnalysis.Tests.Harness;

namespace Roxy.Entities.CodeAnalysis.Tests;

/// <summary>
///   Exercises what the analyzers tell about a system marked as parallel: what it must not have because several
///   threads would share it, what it has that the runtime cannot protect, and a mark that marks nothing.
/// </summary>
public sealed class ParallelDiagnosticTests {
  private const string PREAMBLE = """
    using Roxy.Entities;
    [Component] public struct Position : IComponent { public float X; }
    public struct Gravity { public float Value; }
    public struct Step { public float Value; }
    public sealed class Tally { public long Total; }
    public interface ISink { }
    public struct Counters { public int Rows; public float Sum; }
    public struct Holder { public int[] Values; }

    """;

  public static TheoryData<string, DiagnosticSeverity, string, string, string> Cases
    => new() {
      // ID, severity, primary constructor and body prefix of S, parameters of Execute, text at the location.
      { "ROXY0122", DiagnosticSeverity.Error, "", "ref Position p, [Resource] ref Gravity gravity", "gravity" },
      { "ROXY0124", DiagnosticSeverity.Warning, "(Tally tally) | void Use() => _ = tally;", "ref Position p", "tally" }, {
        "ROXY0124", DiagnosticSeverity.Warning, "(int[] totals) | void Use() => _ = totals;", "ref Position p", "totals"
      }, {
        "ROXY0124", DiagnosticSeverity.Warning, "(string label) | void Use() => _ = label;", "ref Position p", "label"
      },
      { "ROXY0124", DiagnosticSeverity.Warning, "(ISink sink) | void Use() => _ = sink;", "ref Position p", "sink" },
      // A struct that holds a reference shares what it refers to just the same.
      {
        "ROXY0124", DiagnosticSeverity.Warning, "(Holder holder) | void Use() => _ = holder;", "ref Position p",
        "holder"
      }, {
        "ROXY0124", DiagnosticSeverity.Warning, "() | private readonly Tally _tally = new();", "ref Position p",
        "_tally"
      }, {
        "ROXY0124", DiagnosticSeverity.Warning, "() | public Tally Shared { get; } = new();", "ref Position p", "Shared"
      }
    };

  [Theory]
  [MemberData(nameof(Cases))]
  public async Task What_a_parallel_system_must_not_share_is_reported_where_it_is_declared(string id,
    DiagnosticSeverity severity, string declaration, string parameters, string locationText) {
    var token = TestContext.Current.CancellationToken;
    var compilation = GeneratorHarness.Compile(PREAMBLE + System("[Parallel]", declaration, parameters));
    var diagnostic = Assert.Single(await GeneratorHarness.AnalyzeAsync(compilation, token));
    Assert.Equal(id, diagnostic.Id);
    Assert.Equal(severity, diagnostic.Severity);
    var text = await diagnostic.Location.SourceTree!.GetTextAsync(token);
    Assert.Equal(locationText, text.ToString(diagnostic.Location.SourceSpan));
    Assert.Contains("'" + locationText + "'", diagnostic.GetMessage(CultureInfo.InvariantCulture),
      StringComparison.Ordinal);
    // An error stops the runner of the system; a warning does not.
    var (output, result) = GeneratorHarness.RunGenerator(compilation);
    var generated = result.GeneratedTrees.Any(static tree
      => Path.GetFileName(tree.FilePath).StartsWith("S.", StringComparison.Ordinal));
    Assert.Equal(severity != DiagnosticSeverity.Error, generated);
    if (generated) {
      Assert.Empty(GeneratorHarness.Errors(output));
    }
  }

  [Theory]
  [MemberData(nameof(Cases))]
  public async Task The_same_system_without_the_mark_reports_nothing(string id, DiagnosticSeverity severity,
    string declaration, string parameters, string locationText) {
    Assert.NotEmpty(id + severity + locationText);
    var compilation = GeneratorHarness.Compile(PREAMBLE + System("", declaration, parameters));
    Assert.Empty(await GeneratorHarness.AnalyzeAsync(compilation, TestContext.Current.CancellationToken));
  }

  [Theory]
  // Values are copied into the work every thread shares; nothing is shared through them.
  [InlineData("(int scale, Counters counters) | void Use() => _ = scale + counters.Rows;", "ref Position p")]
  // A constructor parameter that is not captured leaves no field behind.
  [InlineData("(Tally tally) | private readonly long _start = tally.Total;", "ref Position p")]
  [InlineData(" | private static readonly Tally Shared = new();", "ref Position p")]
  [InlineData("", "ref Position p, [Input] in Step step, [Resource] in Gravity gravity, Entity entity")]
  [InlineData("", "in Position p")]
  // Each thread records into a buffer of its own, so the buffer of the run is not shared either.
  [InlineData("", "in Position p, Entity entity, CommandBuffer commands")]
  [InlineData("", "ref Position p, CommandBuffer commands, [Input] in Step step")]
  public async Task A_parallel_system_that_shares_nothing_reports_nothing(string declaration, string parameters) {
    var compilation = GeneratorHarness.Compile(PREAMBLE + System("[Parallel]", declaration, parameters));
    Assert.Empty(await GeneratorHarness.AnalyzeAsync(compilation, TestContext.Current.CancellationToken));
    var (output, _) = GeneratorHarness.RunGenerator(compilation);
    Assert.Empty(GeneratorHarness.Errors(output));
  }

  [Fact]
  public async Task Every_error_is_reported_and_the_warning_waits_for_a_system_without_errors() {
    var compilation = GeneratorHarness.Compile(PREAMBLE + System("[Parallel]",
      "(Tally tally) | void Use() => _ = tally;",
      "ref Position p, [Resource] ref Gravity gravity, [Resource] ref Step step, CommandBuffer commands"));
    var diagnostics = await GeneratorHarness.AnalyzeAsync(compilation, TestContext.Current.CancellationToken);
    Assert.Equal(["ROXY0122", "ROXY0122"],
      diagnostics.Select(static diagnostic => diagnostic.Id).Order(StringComparer.Ordinal), StringComparer.Ordinal);
    // Nothing is generated, and nothing cascades from that.
    var (output, result) = GeneratorHarness.RunGenerator(compilation);
    Assert.DoesNotContain(result.GeneratedTrees, static tree
      => Path.GetFileName(tree.FilePath).StartsWith("S.", StringComparison.Ordinal));
    Assert.DoesNotContain(GeneratorHarness.Errors(output), static error
      => error.Id.StartsWith("ROXY", StringComparison.Ordinal));
  }

  [Fact]
  public async Task Every_shared_reference_of_a_system_is_reported() {
    var compilation = GeneratorHarness.Compile(PREAMBLE + System("[Parallel]",
      "(Tally tally, int[] totals) | void Use() => _ = tally.Total + totals.Length;", "ref Position p"));
    var diagnostics = await GeneratorHarness.AnalyzeAsync(compilation, TestContext.Current.CancellationToken);
    Assert.Equal(2, diagnostics.Length);
    Assert.All(diagnostics, static diagnostic => Assert.Equal("ROXY0124", diagnostic.Id));
  }

  [Theory]
  [InlineData("#pragma warning disable ROXY0124\n", "")]
  [InlineData("",
    "[System.Diagnostics.CodeAnalysis.SuppressMessage(\"Roxy.Entities\", \"ROXY0124\", Justification = \"Atomic.\")]")]
  public async Task A_deliberately_shared_reference_can_be_suppressed(string pragma, string attribute) {
    var compilation = GeneratorHarness.Compile(PREAMBLE + pragma + System("[Parallel]" + attribute,
      "(Tally tally) | void Use() => _ = tally;", "ref Position p"));
    Assert.Empty(await GeneratorHarness.AnalyzeAsync(compilation, TestContext.Current.CancellationToken));
  }

  [Fact]
  public async Task The_mark_on_a_type_that_is_no_system_has_no_effect() {
    var token = TestContext.Current.CancellationToken;
    var compilation = GeneratorHarness.Compile(PREAMBLE + "[Parallel] public struct Plain { }");
    var diagnostic = Assert.Single(await GeneratorHarness.AnalyzeAsync(compilation, token));
    Assert.Equal("ROXY0125", diagnostic.Id);
    Assert.Equal(DiagnosticSeverity.Warning, diagnostic.Severity);
    var text = await diagnostic.Location.SourceTree!.GetTextAsync(token);
    Assert.Equal("Parallel", text.ToString(diagnostic.Location.SourceSpan));
    Assert.Contains("'Plain'", diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
  }

  [Fact]
  public void The_rule_against_recording_commands_is_retired_and_its_number_is_not_reused()
    => Assert.DoesNotContain(Descriptors.All, static descriptor
      => string.Equals(descriptor.Id, "ROXY0123", StringComparison.Ordinal));

  // The declaration is "<primary constructor> | <first member>"; either side may be empty.
  private static string System(string attributes, string declaration, string parameters) {
    var parts = declaration.Split('|');
    var constructor = parts[0].Trim();
    var member = parts.Length > 1 ? parts[1].Trim() : string.Empty;
    return "[System]" + attributes + " public readonly partial struct S" + constructor + " : ISystem { " + member +
           " public void Execute(" + parameters + ") { } }";
  }
}

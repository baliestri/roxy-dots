// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Globalization;
using Microsoft.CodeAnalysis;
using Roxy.Entities.CodeAnalysis.Tests.Harness;

namespace Roxy.Entities.CodeAnalysis.Tests;

/// <summary>
///   Exercises what the analyzers can tell about an order constraint by looking at one system: one that names the
///   system itself, contradicts another, repeats another, or can never have an effect.
/// </summary>
public sealed class OrderDiagnosticTests {
  private const string PREAMBLE = """
    using Roxy.Entities;
    [Component] public struct Position : IComponent { public float X; }
    public struct Step { public float Value; }
    [System] public readonly partial struct A : ISystem { public void Execute(ref Position p) { } }
    [System] public readonly partial struct B : ISystem { public void Execute(ref Position p) { } }
    [System] public readonly partial struct Timed : ISystem { public void Execute(ref Position p, [Input] in Step s) { } }
    public readonly struct Handwritten : ISystem { }

    """;

  public static TheoryData<string, DiagnosticSeverity, string, string, string, string> Cases
    => new() {
      // ID, severity, attributes of S, parameters of S, text at the location, text the message contains.
      { "ROXY0118", DiagnosticSeverity.Error, "[RunAfter<S>]", "ref Position p", "RunAfter<S>", "'S'" },
      { "ROXY0118", DiagnosticSeverity.Error, "[RunBefore<A>, RunBefore<S>]", "ref Position p", "RunBefore<S>", "'S'" },
      // The second of the two contradicting attributes, in source order.
      { "ROXY0119", DiagnosticSeverity.Error, "[RunBefore<A>][RunAfter<A>]", "ref Position p", "RunAfter<A>", "'A'" }, {
        "ROXY0119", DiagnosticSeverity.Error, "[RunAfter<A>][RunAfter<B>][RunBefore<A>]", "ref Position p",
        "RunBefore<A>", "'A'"
      },
      { "ROXY0120", DiagnosticSeverity.Info, "[RunAfter<A>][RunAfter<A>]", "ref Position p", "RunAfter<A>", "'A'" }, {
        "ROXY0120", DiagnosticSeverity.Info, "[RunBefore<A>, RunAfter<B>, RunBefore<A>]", "ref Position p",
        "RunBefore<A>", "'A'"
      },
      // The system itself cannot be scheduled.
      {
        "ROXY0121", DiagnosticSeverity.Warning, "[RunAfter<A>]", "ref Position p, [Input] in Step s", "RunAfter<A>",
        "'S'"
      },
      // The system it names cannot be scheduled.
      { "ROXY0121", DiagnosticSeverity.Warning, "[RunBefore<Timed>]", "ref Position p", "RunBefore<Timed>", "'Timed'" }
    };

  [Theory]
  [MemberData(nameof(Cases))]
  public async Task Order_constraint_that_cannot_work_is_reported_on_its_attribute(string id,
    DiagnosticSeverity severity, string attributes, string parameters, string locationText, string messagePart) {
    var token = TestContext.Current.CancellationToken;
    var compilation = GeneratorHarness.Compile(PREAMBLE + System(attributes, parameters));
    var diagnostic = Assert.Single(await GeneratorHarness.AnalyzeAsync(compilation, token));
    Assert.Equal(id, diagnostic.Id);
    Assert.Equal(severity, diagnostic.Severity);
    var text = await diagnostic.Location.SourceTree!.GetTextAsync(token);
    var span = diagnostic.Location.SourceSpan;
    Assert.Equal(locationText, text.ToString(span));
    // When the same text appears twice, the reported one is the later occurrence.
    Assert.Equal(text.ToString().LastIndexOf(locationText, StringComparison.Ordinal), span.Start);
    Assert.Contains(messagePart, diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
    // An error stops the runner of the system; a warning or a suggestion does not.
    var generated = GeneratorHarness.RunGenerator(compilation).Result.GeneratedTrees.Any(static tree
      => Path.GetFileName(tree.FilePath).StartsWith("S.", StringComparison.Ordinal));
    Assert.Equal(severity != DiagnosticSeverity.Error, generated);
  }

  [Theory]
  [InlineData("[RunBefore<A>][RunAfter<B>]")]
  [InlineData("[RunAfter<A>, RunAfter<B>]")]
  // A system written by hand may be schedulable; nothing here can tell that it is not.
  [InlineData("[RunAfter<Handwritten>]")]
  [InlineData("")]
  public async Task Valid_order_constraints_report_nothing(string attributes) {
    var compilation = GeneratorHarness.Compile(PREAMBLE + System(attributes, "ref Position p"));
    Assert.Empty(await GeneratorHarness.AnalyzeAsync(compilation, TestContext.Current.CancellationToken));
    var (output, _) = GeneratorHarness.RunGenerator(compilation);
    Assert.Empty(GeneratorHarness.Errors(output));
  }

  [Fact]
  public async Task Every_error_is_reported_and_advice_waits_for_a_system_without_errors() {
    // Self, contradiction, a repetition, and a target that cannot be scheduled, all at once.
    var compilation = GeneratorHarness.Compile(PREAMBLE + System(
      "[RunAfter<S>][RunBefore<A>][RunAfter<A>][RunAfter<B>][RunAfter<B>][RunBefore<Timed>]", "ref Position p"));
    var diagnostics = await GeneratorHarness.AnalyzeAsync(compilation, TestContext.Current.CancellationToken);
    Assert.Equal(["ROXY0118", "ROXY0119"],
      diagnostics.Select(static diagnostic => diagnostic.Id).Order(StringComparer.Ordinal), StringComparer.Ordinal);
  }

  [Fact]
  public async Task Several_pieces_of_advice_are_reported_together() {
    var compilation = GeneratorHarness.Compile(PREAMBLE + System(
      "[RunAfter<B>][RunAfter<B>][RunAfter<B>][RunBefore<Timed>]", "ref Position p"));
    var diagnostics = await GeneratorHarness.AnalyzeAsync(compilation, TestContext.Current.CancellationToken);
    // Each repetition after the first is one suggestion.
    Assert.Equal(["ROXY0120", "ROXY0120", "ROXY0121"],
      diagnostics.Select(static diagnostic => diagnostic.Id).Order(StringComparer.Ordinal), StringComparer.Ordinal);
  }

  [Fact]
  public async Task Constraint_on_a_type_that_is_no_system_never_has_an_effect() {
    var token = TestContext.Current.CancellationToken;
    var compilation = GeneratorHarness.Compile(PREAMBLE +
                                               "[RunAfter<A>][RunBefore<B>] public struct Plain { }");
    var diagnostics = await GeneratorHarness.AnalyzeAsync(compilation, token);
    Assert.Equal(2, diagnostics.Length);
    Assert.All(diagnostics, static diagnostic =>
    {
      Assert.Equal("ROXY0121", diagnostic.Id);
      Assert.Equal(DiagnosticSeverity.Warning, diagnostic.Severity);
      Assert.Contains("'Plain'", diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
    });
    var text = await diagnostics[0].Location.SourceTree!.GetTextAsync(token);
    Assert.Equal(["RunAfter<A>", "RunBefore<B>"],
      diagnostics.Select(diagnostic => text.ToString(diagnostic.Location.SourceSpan)).Order(StringComparer.Ordinal),
      StringComparer.Ordinal);
  }

  private static string System(string attributes, string parameters)
    => "[System]" + attributes + " public readonly partial struct S : ISystem { public void Execute(" + parameters +
       ") { } }";
}

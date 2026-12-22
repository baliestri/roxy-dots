// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Globalization;
using Microsoft.CodeAnalysis;
using Roxy.Entities.CodeAnalysis.Diagnostics;
using Roxy.Entities.CodeAnalysis.Tests.Harness;

namespace Roxy.Entities.CodeAnalysis.Tests;

/// <summary>Keeps the published diagnostic pages and the descriptors from drifting apart.</summary>
public sealed class CatalogTests {
  private const string HELP_LINK_BASE = "https://github.com/baliestri/roxy-dots/blob/main/wiki/diagnostics/";

  private readonly static IReadOnlyList<DiagnosticPage> _pages = DiagnosticPage.LoadAll();

  public static TheoryData<string> Ids => [.. Descriptors.All.Select(static descriptor => descriptor.Id)];

  [Fact]
  public void Every_descriptor_has_a_page_and_every_page_has_a_descriptor() {
    Assert.Equal(Descriptors.All.Select(static descriptor => descriptor.Id),
      _pages.Select(static page => page.Id).Order(StringComparer.Ordinal), StringComparer.Ordinal);
    Assert.Equal(35, _pages.Count);
    Assert.All(_pages, static page => Assert.Equal(page.Id, page.FileName));
  }

  [Fact]
  public void Pages_state_the_descriptor_title_and_severity() {
    Assert.NotEmpty(_pages);
    foreach (var page in _pages) {
      var descriptor = Descriptors.Get(page.Id);
      Assert.Equal(descriptor.Title.ToString(CultureInfo.InvariantCulture), page.Title);
      var severity = descriptor.DefaultSeverity switch {
        DiagnosticSeverity.Error => "Error",
        DiagnosticSeverity.Warning => "Warning",
        var _ => "Suggestion"
      };
      Assert.Equal(severity, page.Severity);
    }
  }

  [Fact]
  public void Every_descriptor_links_to_its_own_page() {
    foreach (var descriptor in Descriptors.All)
      Assert.Equal(HELP_LINK_BASE + descriptor.Id + ".md", descriptor.HelpLinkUri);
  }

  [Theory]
  [MemberData(nameof(Ids))]
  public async Task Triggering_example_reports_only_its_rule_and_fixed_example_reports_nothing(string id) {
    var token = TestContext.Current.CancellationToken;
    var page = _pages.Single(candidate => string.Equals(candidate.Id, id, StringComparison.Ordinal));
    var triggers = GeneratorHarness.Compile(page.Triggers);
    Assert.Empty(GeneratorHarness.Errors(triggers));
    Assert.Equal([id],
      (await GeneratorHarness.AnalyzeAsync(triggers, token)).Select(static diagnostic => diagnostic.Id)
      .Distinct(StringComparer.Ordinal), StringComparer.Ordinal);

    var corrected = GeneratorHarness.Compile(page.Fixed);
    Assert.Empty(await GeneratorHarness.AnalyzeAsync(corrected, token));
    Assert.Empty(GeneratorHarness.Errors(GeneratorHarness.RunGenerator(corrected).Output));
  }

  [Fact]
  public void Pages_declare_an_automatic_fix_exactly_for_the_rules_a_provider_fixes() {
    Assert.Equal([
        "ROXY0001", "ROXY0002", "ROXY0101", "ROXY0104", "ROXY0108", "ROXY0112", "ROXY0113", "ROXY0118", "ROXY0120",
        "ROXY0125", "ROXY0201"
      ],
      CodeFixHarness.FixableIds, StringComparer.Ordinal);
    Assert.Equal(CodeFixHarness.FixableIds,
      _pages.Where(static page => page.HasAutomaticFix).Select(static page => page.Id), StringComparer.Ordinal);
  }

  [Fact]
  public void Index_links_to_every_page() {
    var index = File.ReadAllText(Path.Combine(DiagnosticPage.WikiRoot, "Diagnostics.md"));
    Assert.All(Descriptors.All, descriptor
      => Assert.Contains($"[{descriptor.Id}](diagnostics/{descriptor.Id}.md)", index, StringComparison.Ordinal));
  }
}

// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.CodeAnalysis.Templates;

namespace Roxy.Entities.CodeAnalysis.Tests;

public sealed class TemplateTests {
  [Fact]
  public void Every_embedded_template_parses_without_errors() {
    Assert.NotEmpty(TemplateRenderer.TemplateNames);
    foreach (var name in TemplateRenderer.TemplateNames)
      Assert.True(TemplateRenderer.TryLoad(name, out var errors), errors);
  }

  [Fact]
  public void Unknown_template_is_reported_instead_of_rendering_nothing() {
    Assert.False(TemplateRenderer.TryLoad("Missing", out var errors));
    Assert.Contains("Missing", errors, StringComparison.Ordinal);
  }

  [Fact]
  public void Every_template_resource_is_listed() {
    var resources = typeof(RoxyGenerator).Assembly.GetManifestResourceNames()
      .Where(static name => name.EndsWith(".sbn", StringComparison.Ordinal))
      .Select(static name => name["Roxy.Entities.CodeAnalysis.Templates.".Length..^".sbn".Length]);
    Assert.Equal(TemplateRenderer.TemplateNames.Order(StringComparer.Ordinal), resources.Order(StringComparer.Ordinal));
  }
}

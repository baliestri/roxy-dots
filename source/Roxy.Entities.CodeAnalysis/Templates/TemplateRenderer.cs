// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Collections.Concurrent;
using System.Collections.Immutable;
using Scriban;
using Scriban.Runtime;

namespace Roxy.Entities.CodeAnalysis.Templates;

/// <summary>
///   Renders the embedded templates. Templates hold loops and substitutions only; models arrive already flattened
///   and formatted as C#.
/// </summary>
internal static class TemplateRenderer {
  internal const string MODULE = "Module";

  internal const string RUNNER = "Runner";

  private readonly static ConcurrentDictionary<string, Template> _cache = new(StringComparer.Ordinal);

  internal static ImmutableArray<string> TemplateNames { get; } = ImmutableArray.Create(MODULE, RUNNER);

  internal static string Render(string name, ScriptObject model) {
    // Strict variables turn a misspelled template variable into a failure instead of empty output.
    var context = new TemplateContext(StringComparer.Ordinal) { StrictVariables = true };
    context.PushGlobal(model);
    return Load(name).Render(context);
  }

  /// <summary>Parses a template and reports its errors, without exposing template types to callers.</summary>
  internal static bool TryLoad(string name, out string errors) {
    try {
      Load(name);
      errors = string.Empty;
      return true;
    }
    catch (InvalidOperationException exception) {
      errors = exception.Message;
      return false;
    }
  }

  internal static ScriptObject CreateObject()
    => new(StringComparer.Ordinal);

  private static Template Load(string name)
    => _cache.GetOrAdd(name, static key => Parse(key));

  private static Template Parse(string name) {
    var resource = "Roxy.Entities.CodeAnalysis.Templates." + name + ".sbn";
    using var stream = typeof(TemplateRenderer).Assembly.GetManifestResourceStream(resource)
                       ?? throw new InvalidOperationException("Embedded template not found: " + resource);
    using var reader = new StreamReader(stream);
    // Normalizing line endings keeps generated text identical regardless of how the repository was checked out.
    var text = reader.ReadToEnd().Replace("\r\n", "\n");
    var template = Template.Parse(text, name);
    if (template.HasErrors) {
      throw new InvalidOperationException("Template " + name + " has errors: " + template.Messages);
    }

    return template;
  }
}

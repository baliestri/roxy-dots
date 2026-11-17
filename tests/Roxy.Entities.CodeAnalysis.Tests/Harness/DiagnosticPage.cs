// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.CodeAnalysis.Tests.Harness;

/// <summary>One page of <c>wiki/diagnostics</c>, read through the fixed layout every page follows.</summary>
/// <param name="FileName">The file name without extension; it must be the diagnostic identifier.</param>
/// <param name="Id">The identifier in the heading.</param>
/// <param name="Title">The title in the heading.</param>
/// <param name="Severity">The declared severity: Error, Warning, or Suggestion.</param>
/// <param name="Triggers">The code of the "Triggers" section.</param>
/// <param name="Fixed">The code of the "Fixed" section.</param>
/// <param name="HasAutomaticFix">Whether the "Automatic fixes" section lists at least one fix.</param>
internal sealed record DiagnosticPage(
  string FileName,
  string Id,
  string Title,
  string Severity,
  string Triggers,
  string Fixed,
  bool HasAutomaticFix
) {
  private const string SEVERITY_PREFIX = "**Severity:** ";
  private const string NO_FIX_PREFIX = "No automatic fix";

  internal static string WikiRoot { get; } = FindWikiRoot();

  internal static IReadOnlyList<DiagnosticPage> LoadAll() {
    var directory = Path.Combine(WikiRoot, "diagnostics");
    return Directory.Exists(directory)
      ? [.. Directory.EnumerateFiles(directory, "*.md").Order(StringComparer.Ordinal).Select(Load)]
      : [];
  }

  private static DiagnosticPage Load(string path) {
    var lines = File.ReadAllLines(path);
    var heading = lines[0];
    var separator = heading.IndexOf(": ", StringComparison.Ordinal);
    if (!heading.StartsWith("# ", StringComparison.Ordinal) ||
        separator < 0) {
      throw new InvalidDataException($"'{path}' must start with '# <ID>: <title>'.");
    }

    var severity = lines.Single(static line => line.StartsWith(SEVERITY_PREFIX, StringComparison.Ordinal));
    var fixes = Section(lines, "## Automatic fixes", path).Where(static line => line.Length != 0).ToArray();
    return new DiagnosticPage(Path.GetFileNameWithoutExtension(path), heading[2..separator],
      heading[(separator + 2)..], severity[SEVERITY_PREFIX.Length..], Code(lines, "## Triggers", path),
      Code(lines, "## Fixed", path),
      fixes.Length != 0 && !fixes[0].StartsWith(NO_FIX_PREFIX, StringComparison.Ordinal));
  }

  private static string Code(string[] lines, string heading, string path) {
    var section = Section(lines, heading, path);
    var start = Array.IndexOf(section, "```csharp");
    var end = Array.IndexOf(section, "```", start + 1);
    if (start < 0 ||
        end < 0) {
      throw new InvalidDataException($"'{heading}' in '{path}' must contain one csharp code block.");
    }

    return string.Join('\n', section[(start + 1)..end]);
  }

  private static string[] Section(string[] lines, string heading, string path) {
    var start = Array.IndexOf(lines, heading);
    if (start < 0) {
      throw new InvalidDataException($"'{path}' has no '{heading}' section.");
    }

    var end = Array.FindIndex(lines, start + 1, static line => line.StartsWith("## ", StringComparison.Ordinal));
    return lines[(start + 1)..(end < 0 ? lines.Length : end)];
  }

  private static string FindWikiRoot() {
    for (var directory = new DirectoryInfo(AppContext.BaseDirectory);
         directory is not null;
         directory = directory.Parent)
      if (File.Exists(Path.Combine(directory.FullName, "Roxy.slnx"))) {
        return Path.Combine(directory.FullName, "wiki");
      }

    throw new DirectoryNotFoundException("The repository root was not found above the test assembly.");
  }
}

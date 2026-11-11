// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under zlib license.
// See the LICENSE file in the repository root for full license text.

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;

namespace Roxy.Entities.CodeAnalysis.Tests.Harness;

/// <summary>Applies a code fix to a source in an in-memory workspace, the way an IDE would.</summary>
internal static class CodeFixHarness {
  /// <summary>
  ///   Applies the fix with the given equivalence key to the first diagnostic with the given identifier.
  ///   Returns the fixed source, or null when the provider does not offer that fix.
  /// </summary>
  internal static async Task<string?> ApplyAsync(string source, string diagnosticId, CodeFixProvider provider,
    string equivalenceKey, CancellationToken cancellationToken) {
    Assert.Contains(diagnosticId, provider.FixableDiagnosticIds, StringComparer.Ordinal);
    using var workspace = new AdhocWorkspace();
    var document = workspace.CurrentSolution.AddProject("Consumer", "Consumer", LanguageNames.CSharp)
      .WithCompilationOptions(GeneratorHarness.Options).WithMetadataReferences(GeneratorHarness.References)
      .AddDocument("Source0.cs", source);
    var compilation = (CSharpCompilation)(await document.Project.GetCompilationAsync(cancellationToken)
      .ConfigureAwait(false))!;
    var diagnostics = await GeneratorHarness.AnalyzeAsync(compilation, cancellationToken).ConfigureAwait(false);
    var diagnostic = diagnostics.First(candidate
      => string.Equals(candidate.Id, diagnosticId, StringComparison.Ordinal));
    var actions = new List<CodeAction>();
    await provider.RegisterCodeFixesAsync(new CodeFixContext(document, diagnostic,
      (action, _) => actions.Add(action), cancellationToken)).ConfigureAwait(false);
    var chosen = actions.Find(action
      => string.Equals(action.EquivalenceKey, equivalenceKey, StringComparison.Ordinal));
    if (chosen is null) {
      return null;
    }

    var operations = await chosen.GetOperationsAsync(cancellationToken).ConfigureAwait(false);
    var changed = operations.OfType<ApplyChangesOperation>().Single().ChangedSolution;
    var text = await changed.GetDocument(document.Id)!.GetTextAsync(cancellationToken).ConfigureAwait(false);
    return text.ToString();
  }
}

// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Collections.Immutable;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Roxy.Entities.CodeAnalysis.CodeFixes;

namespace Roxy.Entities.CodeAnalysis.Tests.Harness;

/// <summary>Applies code fixes to a source in an in-memory workspace, the way an IDE would.</summary>
internal static class CodeFixHarness {
  /// <summary>Every code fix provider the code fixes assembly declares.</summary>
  internal static ImmutableArray<Type> ProviderTypes { get; } = [
    .. typeof(ImplementComponentCodeFix).Assembly.GetTypes()
      .Where(static type => !type.IsAbstract && typeof(CodeFixProvider).IsAssignableFrom(type))
      .OrderBy(static type => type.Name, StringComparer.Ordinal)
  ];

  /// <summary>The identifiers some provider of the code fixes assembly declares as fixable, sorted.</summary>
  internal static ImmutableArray<string> FixableIds { get; } = [
    .. ProviderTypes.SelectMany(static type => ((CodeFixProvider)Activator.CreateInstance(type)!).FixableDiagnosticIds)
      .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)
  ];

  internal static bool IsExported(Type provider)
    => provider.GetCustomAttribute<ExportCodeFixProviderAttribute>() is { Languages: [LanguageNames.CSharp] };

  /// <summary>
  ///   Applies the fix with the given equivalence key to the first diagnostic with the given identifier.
  ///   Returns the fixed source, or null when the provider does not offer that fix.
  /// </summary>
  internal static async Task<string?> ApplyAsync(string source, string diagnosticId, CodeFixProvider provider,
    string equivalenceKey, CancellationToken cancellationToken) {
    Assert.Contains(diagnosticId, provider.FixableDiagnosticIds, StringComparer.Ordinal);
    using var workspace = new AdhocWorkspace();
    var (document, diagnostics) = await AnalyzeAsync(workspace, source, diagnosticId, cancellationToken)
      .ConfigureAwait(false);
    var actions = new List<CodeAction>();
    await provider.RegisterCodeFixesAsync(new CodeFixContext(document, diagnostics[0],
      (action, _) => actions.Add(action), cancellationToken)).ConfigureAwait(false);
    var chosen = actions.Find(action
      => string.Equals(action.EquivalenceKey, equivalenceKey, StringComparison.Ordinal));
    return chosen is null
      ? null
      : await ApplyAsync(chosen, document.Id, cancellationToken).ConfigureAwait(false);
  }

  /// <summary>Applies one fix to every diagnostic with the given identifier in the document, in one action.</summary>
  internal static async Task<string> FixAllAsync(string source, string diagnosticId, CodeFixProvider provider,
    string equivalenceKey, CancellationToken cancellationToken) {
    Assert.Contains(diagnosticId, provider.FixableDiagnosticIds, StringComparer.Ordinal);
    using var workspace = new AdhocWorkspace();
    var (document, diagnostics) = await AnalyzeAsync(workspace, source, diagnosticId, cancellationToken)
      .ConfigureAwait(false);
    var context = new FixAllContext(document, provider, FixAllScope.Document, equivalenceKey, [diagnosticId],
      new FixedDiagnostics(diagnostics), cancellationToken);
    var action = await provider.GetFixAllProvider()!.GetFixAsync(context).ConfigureAwait(false);
    Assert.NotNull(action);
    return await ApplyAsync(action, document.Id, cancellationToken).ConfigureAwait(false);
  }

  private static async Task<(Document Document, ImmutableArray<Diagnostic> Diagnostics)> AnalyzeAsync(
    AdhocWorkspace workspace, string source, string diagnosticId, CancellationToken cancellationToken) {
    var document = workspace.CurrentSolution.AddProject("Consumer", "Consumer", LanguageNames.CSharp)
      .WithCompilationOptions(GeneratorHarness.Options).WithMetadataReferences(GeneratorHarness.References)
      .AddDocument("Source0.cs", source);
    var compilation = (CSharpCompilation)(await document.Project.GetCompilationAsync(cancellationToken)
      .ConfigureAwait(false))!;
    var all = await GeneratorHarness.AnalyzeAsync(compilation, cancellationToken).ConfigureAwait(false);
    var diagnostics = all.Where(candidate => string.Equals(candidate.Id, diagnosticId, StringComparison.Ordinal))
      .OrderBy(static candidate => candidate.Location.SourceSpan.Start).ToImmutableArray();
    Assert.NotEmpty(diagnostics);
    return (document, diagnostics);
  }

  private static async Task<string> ApplyAsync(CodeAction action, DocumentId documentId,
    CancellationToken cancellationToken) {
    var operations = await action.GetOperationsAsync(cancellationToken).ConfigureAwait(false);
    var changed = operations.OfType<ApplyChangesOperation>().Single().ChangedSolution;
    var text = await changed.GetDocument(documentId)!.GetTextAsync(cancellationToken).ConfigureAwait(false);
    return text.ToString();
  }

  /// <summary>Hands the batch fixer the diagnostics the analyzers already produced.</summary>
  private sealed class FixedDiagnostics(ImmutableArray<Diagnostic> diagnostics) : FixAllContext.DiagnosticProvider {
    public override Task<IEnumerable<Diagnostic>> GetAllDiagnosticsAsync(Project project,
      CancellationToken cancellationToken)
      => Task.FromResult<IEnumerable<Diagnostic>>(diagnostics);

    public override Task<IEnumerable<Diagnostic>> GetDocumentDiagnosticsAsync(Document document,
      CancellationToken cancellationToken)
      => Task.FromResult<IEnumerable<Diagnostic>>(diagnostics);

    public override Task<IEnumerable<Diagnostic>> GetProjectDiagnosticsAsync(Project project,
      CancellationToken cancellationToken)
      => Task.FromResult<IEnumerable<Diagnostic>>([]);
  }
}

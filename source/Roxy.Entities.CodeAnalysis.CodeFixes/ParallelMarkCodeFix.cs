// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Collections.Immutable;
using System.Composition;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Roxy.Entities.CodeAnalysis.Classification;

namespace Roxy.Entities.CodeAnalysis.CodeFixes;

/// <summary>
///   Removes a <c>[Parallel]</c> from a type that is not a system, leaving every other attribute as written.
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(ParallelMarkCodeFix))]
[Shared]
public sealed class ParallelMarkCodeFix : CodeFixProvider {
  private const string TITLE = "Remove [Parallel]";
  private const string KEY = "Roxy.RemoveParallel";

  public override ImmutableArray<string> FixableDiagnosticIds { get; } = [DiagnosticIds.PARALLEL_WITHOUT_EFFECT];

  public override FixAllProvider GetFixAllProvider()
    => WellKnownFixAllProviders.BatchFixer;

  public override async Task RegisterCodeFixesAsync(CodeFixContext context) {
    var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
    if (root?.FindNode(context.Span) is not AttributeSyntax { Parent: AttributeListSyntax list } attribute) {
      return;
    }

    var document = context.Document;
    foreach (var diagnostic in context.Diagnostics)
      context.RegisterCodeFix(CodeAction.Create(TITLE,
          _ => Task.FromResult(document.WithSyntaxRoot(AttributeRemoval.Remove(root, list, attribute))), KEY),
        diagnostic);
  }
}

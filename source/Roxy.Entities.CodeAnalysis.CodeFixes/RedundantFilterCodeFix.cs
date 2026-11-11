// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under zlib license.
// See the LICENSE file in the repository root for full license text.

using System.Collections.Immutable;
using System.Composition;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Roxy.Entities.CodeAnalysis.Classification;

namespace Roxy.Entities.CodeAnalysis.CodeFixes;

/// <summary>Removes a <c>[WithAll]</c> that repeats a column, leaving every other attribute as written.</summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(RedundantFilterCodeFix))]
[Shared]
public sealed class RedundantFilterCodeFix : CodeFixProvider {
  private const string TITLE = "Remove the redundant filter";
  private const string KEY = "Roxy.RemoveRedundantFilter";

  public override ImmutableArray<string> FixableDiagnosticIds { get; } = [DiagnosticIds.REDUNDANT_FILTER];

  public override FixAllProvider GetFixAllProvider()
    => WellKnownFixAllProviders.BatchFixer;

  public override async Task RegisterCodeFixesAsync(CodeFixContext context) {
    var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
    if (root?.FindNode(context.Span) is not AttributeSyntax { Parent: AttributeListSyntax list } attribute) {
      return;
    }

    var document = context.Document;
    context.RegisterCodeFix(CodeAction.Create(TITLE,
      _ => Task.FromResult(document.WithSyntaxRoot(Remove(root, list, attribute))), KEY), context.Diagnostics);
  }

  private static SyntaxNode Remove(SyntaxNode root, AttributeListSyntax list, AttributeSyntax attribute) {
    if (list.Attributes.Count > 1) {
      // Removing one of several keeps the list; the separator next to the attribute goes with it.
      var attributes = list.Attributes.Remove(attribute);
      return root.ReplaceNode(list, list.WithAttributes(attributes.Replace(attributes[0],
        attributes[0].WithLeadingTrivia(list.Attributes[0].GetLeadingTrivia()))));
    }

    if (list.Parent is not { } owner) {
      return root;
    }

    // The whole list goes, with its line. When it opened the declaration it also carried the comments and the
    // indentation above it, which now belong to whatever comes next.
    var first = list.GetFirstToken();
    var opensDeclaration = owner.GetFirstToken() == first;
    // A list glued to the one before it, as in [A][B] rest, owns the only space that separates them from the rest.
    var isGluedToPrevious = !opensDeclaration && first.GetPreviousToken().TrailingTrivia.Count == 0;
    var trimmed = owner.RemoveNode(list,
      isGluedToPrevious ? SyntaxRemoveOptions.KeepTrailingTrivia : SyntaxRemoveOptions.KeepNoTrivia)!;
    return root.ReplaceNode(owner, opensDeclaration ? trimmed.WithLeadingTrivia(list.GetLeadingTrivia()) : trimmed);
  }
}

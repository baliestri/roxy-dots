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
///   Removes a <c>[RunBefore]</c> or <c>[RunAfter]</c> that names its own system or repeats another one, leaving
///   every other attribute as written.
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(OrderConstraintCodeFix))]
[Shared]
public sealed class OrderConstraintCodeFix : CodeFixProvider {
  private const string SELF_TITLE = "Remove the constraint";
  private const string SELF_KEY = "Roxy.RemoveSelfOrder";
  private const string REPEATED_TITLE = "Remove the repeated constraint";
  private const string REPEATED_KEY = "Roxy.RemoveRepeatedOrder";

  public override ImmutableArray<string> FixableDiagnosticIds { get; } =
    [DiagnosticIds.SELF_ORDER, DiagnosticIds.DUPLICATE_ORDER];

  public override FixAllProvider GetFixAllProvider()
    => WellKnownFixAllProviders.BatchFixer;

  public override async Task RegisterCodeFixesAsync(CodeFixContext context) {
    var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
    if (root?.FindNode(context.Span) is not AttributeSyntax { Parent: AttributeListSyntax list } attribute) {
      return;
    }

    var document = context.Document;
    foreach (var diagnostic in context.Diagnostics) {
      var self = string.Equals(diagnostic.Id, DiagnosticIds.SELF_ORDER, StringComparison.Ordinal);
      context.RegisterCodeFix(CodeAction.Create(self ? SELF_TITLE : REPEATED_TITLE,
        _ => Task.FromResult(document.WithSyntaxRoot(AttributeRemoval.Remove(root, list, attribute))),
        self ? SELF_KEY : REPEATED_KEY), diagnostic);
    }
  }
}

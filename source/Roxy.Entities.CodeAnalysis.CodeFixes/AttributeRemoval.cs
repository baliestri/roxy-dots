// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Roxy.Entities.CodeAnalysis.CodeFixes;

/// <summary>
///   Removes one attribute and leaves every other one as written, without the formatter: what moves is only the
///   trivia that belonged to the attribute.
/// </summary>
internal static class AttributeRemoval {
  internal static SyntaxNode Remove(SyntaxNode root, AttributeListSyntax list, AttributeSyntax attribute) {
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

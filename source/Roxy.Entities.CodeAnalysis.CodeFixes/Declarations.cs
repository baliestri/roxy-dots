// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Roxy.Entities.CodeAnalysis.CodeFixes;

/// <summary>
///   Edits of a type declaration shared by the code fixes. Every edit touches only the declaration header and
///   keeps the surrounding trivia, so comments, layout, and member bodies stay as written.
/// </summary>
/// <remarks>
///   Nothing here relies on the formatter or the simplifier: both rewrite the lines around what they touch. Names
///   arrive already minimal and every added token carries explicit trivia.
/// </remarks>
internal static class Declarations {
  internal static bool Has(TypeDeclarationSyntax declaration, SyntaxKind modifier)
    => declaration.Modifiers.Any(modifier);

  /// <summary>Adds a modifier unless it is present. <c>partial</c> goes last and <c>readonly</c> before it.</summary>
  internal static TypeDeclarationSyntax AddModifier(TypeDeclarationSyntax declaration, SyntaxKind modifier) {
    if (Has(declaration, modifier)) {
      return declaration;
    }

    var modifiers = declaration.Modifiers;
    var partial = modifiers.IndexOf(SyntaxKind.PartialKeyword);
    var index = modifier == SyntaxKind.PartialKeyword || partial < 0 ? modifiers.Count : partial;
    var token = Token(modifier, true);
    if (index != 0) {
      return declaration.WithModifiers(modifiers.Insert(index, token));
    }

    // The new modifier becomes the first token after the attributes, so it takes over the leading trivia.
    if (modifiers.Count == 0) {
      var keyword = declaration.Keyword;
      return declaration.WithKeyword(keyword.WithLeadingTrivia(SyntaxTriviaList.Empty))
        .WithModifiers(SyntaxFactory.TokenList(token.WithLeadingTrivia(keyword.LeadingTrivia)));
    }

    var first = modifiers[0];
    return declaration.WithModifiers(modifiers.Replace(first, first.WithLeadingTrivia(SyntaxTriviaList.Empty))
      .Insert(0, token.WithLeadingTrivia(first.LeadingTrivia)));
  }

  /// <summary>Appends a type to the base list, creating the list when the declaration has none.</summary>
  internal static TypeDeclarationSyntax AddBaseType(TypeDeclarationSyntax declaration, string name) {
    var type = SyntaxFactory.SimpleBaseType(SyntaxFactory.ParseTypeName(name));
    if (declaration.BaseList is { Types.Count: > 0 } existing) {
      var last = existing.Types[^1];
      var types = existing.Types.Replace(last, last.WithoutTrailingTrivia())
        .Add(type.WithTrailingTrivia(last.GetTrailingTrivia()));
      var separator = types.GetSeparator(types.SeparatorCount - 1);
      return declaration.WithBaseList(existing.WithTypes(types.ReplaceSeparator(separator,
        Token(SyntaxKind.CommaToken, true))));
    }

    // The base list goes right after the name, its type parameters, or its primary constructor parameters.
    var anchor = declaration.ParameterList?.CloseParenToken ??
                 declaration.TypeParameterList?.GreaterThanToken ?? declaration.Identifier;
    var list = SyntaxFactory
      .BaseList(Token(SyntaxKind.ColonToken, true), SyntaxFactory.SingletonSeparatedList<BaseTypeSyntax>(type))
      .WithTrailingTrivia(anchor.TrailingTrivia);
    return declaration.ReplaceToken(anchor, anchor.WithTrailingTrivia(SyntaxFactory.Space)).WithBaseList(list);
  }

  /// <summary>Adds an attribute on its own line above the declaration, below its documentation.</summary>
  internal static TypeDeclarationSyntax AddAttribute(TypeDeclarationSyntax declaration, string name,
    SyntaxTrivia endOfLine) {
    var leading = declaration.GetLeadingTrivia();
    var indentation = leading.Count != 0 && leading[^1].IsKind(SyntaxKind.WhitespaceTrivia)
      ? SyntaxFactory.TriviaList(leading[^1])
      : SyntaxTriviaList.Empty;
    var attribute = SyntaxFactory.AttributeList(Token(SyntaxKind.OpenBracketToken, false), null,
        SyntaxFactory.SingletonSeparatedList(SyntaxFactory.Attribute(SyntaxFactory.ParseName(name))),
        Token(SyntaxKind.CloseBracketToken, false))
      .WithLeadingTrivia(leading).WithTrailingTrivia(endOfLine);
    var indented = declaration.WithLeadingTrivia(indentation);
    return indented.WithAttributeLists(indented.AttributeLists.Insert(0, attribute));
  }

  /// <summary>The line ending the document already uses, so an added line does not mix endings.</summary>
  internal static SyntaxTrivia EndOfLineOf(SyntaxNode root) {
    foreach (var trivia in root.DescendantTrivia())
      if (trivia.IsKind(SyntaxKind.EndOfLineTrivia)) {
        return trivia;
      }

    return SyntaxFactory.CarriageReturnLineFeed;
  }

  // The factory's default tokens carry elastic trivia, which invites the formatter to rewrite the lines around
  // them. Explicit trivia keeps the edit confined to the tokens it adds.
  private static SyntaxToken Token(SyntaxKind kind, bool followedBySpace)
    => SyntaxFactory.Token(SyntaxTriviaList.Empty, kind,
      followedBySpace ? SyntaxFactory.TriviaList(SyntaxFactory.Space) : SyntaxTriviaList.Empty);
}

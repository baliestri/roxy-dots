// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Roxy.Entities.CodeAnalysis.CodeFixes;

/// <summary>The type declaration a diagnostic was reported on, with what a fix needs to edit it.</summary>
internal sealed class TypeTarget {
  private const string ATTRIBUTE_SUFFIX = "Attribute";

  private readonly SemanticModel _model;

  private TypeTarget(SyntaxNode root, TypeDeclarationSyntax declaration, INamedTypeSymbol symbol,
    SemanticModel model) {
    Root = root;
    Declaration = declaration;
    Symbol = symbol;
    _model = model;
  }

  internal SyntaxNode Root { get; }

  internal TypeDeclarationSyntax Declaration { get; }

  internal INamedTypeSymbol Symbol { get; }

  internal static async Task<TypeTarget?> FindAsync(CodeFixContext context) {
    var cancellationToken = context.CancellationToken;
    var root = await context.Document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
    var declaration = root?.FindToken(context.Span.Start).Parent?.AncestorsAndSelf()
      .OfType<TypeDeclarationSyntax>().FirstOrDefault();
    if (root is null ||
        declaration is null) {
      return null;
    }

    var model = await context.Document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);
    return model?.GetDeclaredSymbol(declaration, cancellationToken) is { } symbol
      ? new TypeTarget(root, declaration, symbol, model)
      : null;
  }

  /// <summary>
  ///   The shortest name that refers to a runtime type at the declaration, given the usings in scope. Returns
  ///   null when the runtime type is not in the compilation.
  /// </summary>
  internal string? NameOf(string metadataName, bool asAttribute = false) {
    if (_model.Compilation.GetTypeByMetadataName(metadataName) is not { } type) {
      return null;
    }

    var name = type.ToMinimalDisplayString(_model, Declaration.SpanStart);
    return asAttribute && name.EndsWith(ATTRIBUTE_SUFFIX, StringComparison.Ordinal)
      ? name.Substring(0, name.Length - ATTRIBUTE_SUFFIX.Length)
      : name;
  }
}

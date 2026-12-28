// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Collections.Immutable;
using System.Composition;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Roxy.Entities.CodeAnalysis.Classification;

namespace Roxy.Entities.CodeAnalysis.CodeFixes;

/// <summary>
///   Gives a system the shape the generator needs: <c>partial</c>, <c>readonly</c> when that is safe,
///   <c>ISystem</c>, and <c>partial</c> on every containing type. It is not offered for generic declarations,
///   which no modifier can make valid, nor for file-local ones, because removing <c>file</c> lets other files see the
///   type.
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(SystemShapeCodeFix))]
[Shared]
public sealed class SystemShapeCodeFix : CodeFixProvider {
  private const string TITLE = "Make a readonly partial struct that implements ISystem";
  private const string KEY = "Roxy.FixSystemShape";

  public override ImmutableArray<string> FixableDiagnosticIds { get; } = [DiagnosticIds.INVALID_SYSTEM_SHAPE];

  public override FixAllProvider GetFixAllProvider()
    => WellKnownFixAllProviders.BatchFixer;

  public override async Task RegisterCodeFixesAsync(CodeFixContext context) {
    if (await TypeTarget.FindAsync(context).ConfigureAwait(false) is not { } target ||
        target.Symbol.TypeKind != TypeKind.Struct ||
        IsInGenericOrFileLocal(target.Symbol) ||
        target.NameOf(KnownTypes.SYSTEM_INTERFACE) is not { } name) {
      return;
    }

    var (root, declaration, symbol) = (target.Root, target.Declaration, target.Symbol);
    var addReadOnly = !symbol.IsReadOnly && HasOnlyImmutableState(symbol);
    var addInterface = !KnownTypes.Implements(symbol, KnownTypes.SYSTEM_INTERFACE);
    var containers = declaration.Ancestors().OfType<TypeDeclarationSyntax>()
      .Where(static container => !Declarations.Has(container, SyntaxKind.PartialKeyword)).ToImmutableArray();
    if (!addReadOnly &&
        !addInterface &&
        containers.IsEmpty &&
        Declarations.Has(declaration, SyntaxKind.PartialKeyword)) {
      // Nothing safe is left to change: the struct only lacks readonly and has mutable state.
      return;
    }

    var document = context.Document;
    context.RegisterCodeFix(CodeAction.Create(TITLE, _ => Task.FromResult(document.WithSyntaxRoot(
        root.ReplaceNodes(containers.Add(declaration), (original, rewritten) => original == declaration
          ? Reshape(rewritten, addReadOnly, addInterface ? name : null)
          : Declarations.AddModifier(rewritten, SyntaxKind.PartialKeyword)))), KEY),
      context.Diagnostics);
  }

  private static TypeDeclarationSyntax Reshape(TypeDeclarationSyntax declaration, bool addReadOnly,
    string? interfaceName) {
    var result = Declarations.AddModifier(declaration, SyntaxKind.PartialKeyword);
    if (addReadOnly) {
      result = Declarations.AddModifier(result, SyntaxKind.ReadOnlyKeyword);
    }

    return interfaceName is null ? result : Declarations.AddBaseType(result, interfaceName);
  }

  private static bool IsInGenericOrFileLocal(INamedTypeSymbol type) {
    for (var current = type; current is not null; current = current.ContainingType)
      if (current.IsGenericType ||
          current.IsFileLocal) {
        return true;
      }

    return false;
  }

  // A readonly struct rejects mutable fields and settable auto-properties, whose backing fields are mutable too.
  // The storage of a captured primary constructor parameter is not declared by the author and becomes readonly
  // together with the struct, so it does not count.
  private static bool HasOnlyImmutableState(INamedTypeSymbol type) {
    foreach (var member in type.GetMembers())
      if (member is IFieldSymbol { IsStatic: false, IsReadOnly: false } field &&
          (!field.IsImplicitlyDeclared || field.AssociatedSymbol is IPropertySymbol)) {
        return false;
      }

    return true;
  }
}

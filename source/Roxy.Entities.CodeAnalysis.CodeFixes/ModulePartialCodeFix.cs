// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Collections.Immutable;
using System.Composition;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Roxy.Entities.CodeAnalysis.Classification;

namespace Roxy.Entities.CodeAnalysis.CodeFixes;

/// <summary>
///   Makes a module partial. It is only offered for a top-level, non-generic struct that is not file-local, because
///   <c>partial</c> alone does not make any other module valid.
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(ModulePartialCodeFix))]
[Shared]
public sealed class ModulePartialCodeFix : CodeFixProvider {
  private const string TITLE = "Make the module partial";
  private const string KEY = "Roxy.MakeModulePartial";

  public override ImmutableArray<string> FixableDiagnosticIds { get; } = [DiagnosticIds.INVALID_MODULE_SHAPE];

  public override FixAllProvider GetFixAllProvider()
    => WellKnownFixAllProviders.BatchFixer;

  public override async Task RegisterCodeFixesAsync(CodeFixContext context) {
    if (await TypeTarget.FindAsync(context).ConfigureAwait(false) is not { } target ||
        target.Symbol is not {
          TypeKind: TypeKind.Struct, ContainingType: null, IsGenericType: false, IsFileLocal: false
        } ||
        Declarations.Has(target.Declaration, SyntaxKind.PartialKeyword)) {
      return;
    }

    var document = context.Document;
    context.RegisterCodeFix(CodeAction.Create(TITLE,
      _ => Task.FromResult(document.WithSyntaxRoot(target.Root.ReplaceNode(target.Declaration,
        Declarations.AddModifier(target.Declaration, SyntaxKind.PartialKeyword)))), KEY), context.Diagnostics);
  }
}

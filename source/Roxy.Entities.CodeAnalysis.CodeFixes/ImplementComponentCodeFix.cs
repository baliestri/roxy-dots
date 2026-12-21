// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Collections.Immutable;
using System.Composition;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Roxy.Entities.CodeAnalysis.Classification;

namespace Roxy.Entities.CodeAnalysis.CodeFixes;

/// <summary>Adds <c>IComponent</c> to a type marked as a component or tag that does not implement it.</summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(ImplementComponentCodeFix))]
[Shared]
public sealed class ImplementComponentCodeFix : CodeFixProvider {
  private const string TITLE = "Implement IComponent";
  private const string KEY = "Roxy.ImplementIComponent";

  public override ImmutableArray<string> FixableDiagnosticIds { get; }
    = [DiagnosticIds.MISSING_COMPONENT_INTERFACE];

  public override FixAllProvider GetFixAllProvider()
    => WellKnownFixAllProviders.BatchFixer;

  public override async Task RegisterCodeFixesAsync(CodeFixContext context) {
    if (await TypeTarget.FindAsync(context).ConfigureAwait(false) is not { } target ||
        target.NameOf(KnownTypes.COMPONENT_INTERFACE) is not { } name) {
      return;
    }

    var document = context.Document;
    context.RegisterCodeFix(CodeAction.Create(TITLE,
      _ => Task.FromResult(document.WithSyntaxRoot(target.Root.ReplaceNode(target.Declaration,
        Declarations.AddBaseType(target.Declaration, name)))), KEY), context.Diagnostics);
  }
}

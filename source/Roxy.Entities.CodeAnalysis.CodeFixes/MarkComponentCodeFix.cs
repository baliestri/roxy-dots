// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Collections.Immutable;
using System.Composition;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Roxy.Entities.CodeAnalysis.Classification;

namespace Roxy.Entities.CodeAnalysis.CodeFixes;

/// <summary>
///   Marks a struct that implements <c>IComponent</c>: as a component when it declares instance fields, as a
///   tag when it declares none. Only the marker that yields a valid declaration is offered.
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(MarkComponentCodeFix))]
[Shared]
public sealed class MarkComponentCodeFix : CodeFixProvider {
  private const string COMPONENT_TITLE = "Mark as [Component]";
  private const string COMPONENT_KEY = "Roxy.MarkComponent";
  private const string TAG_TITLE = "Mark as [Tag]";
  private const string TAG_KEY = "Roxy.MarkTag";

  public override ImmutableArray<string> FixableDiagnosticIds { get; } = [DiagnosticIds.MISSING_MARKER];

  public override FixAllProvider GetFixAllProvider()
    => WellKnownFixAllProviders.BatchFixer;

  public override async Task RegisterCodeFixesAsync(CodeFixContext context) {
    if (await TypeTarget.FindAsync(context).ConfigureAwait(false) is not { } target) {
      return;
    }

    var hasData = false;
    foreach (var member in target.Symbol.GetMembers())
      if (member is IFieldSymbol { IsStatic: false }) {
        hasData = true;
        break;
      }

    if (target.NameOf(hasData ? KnownTypes.COMPONENT_ATTRIBUTE : KnownTypes.TAG_ATTRIBUTE, true) is not { } name) {
      return;
    }

    var document = context.Document;
    context.RegisterCodeFix(CodeAction.Create(hasData ? COMPONENT_TITLE : TAG_TITLE,
      _ => Task.FromResult(document.WithSyntaxRoot(target.Root.ReplaceNode(target.Declaration,
        Declarations.AddAttribute(target.Declaration, name, Declarations.EndOfLineOf(target.Root))))),
      hasData ? COMPONENT_KEY : TAG_KEY), context.Diagnostics);
  }
}

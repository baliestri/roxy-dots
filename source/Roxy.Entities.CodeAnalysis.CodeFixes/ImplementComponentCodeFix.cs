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
///   Adds the interface that the marker of a type asks for: <c>IBufferElement</c> for a buffer element, and
///   <c>IComponent</c> for a component or tag.
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(ImplementComponentCodeFix))]
[Shared]
public sealed class ImplementComponentCodeFix : CodeFixProvider {
  private const string COMPONENT_TITLE = "Implement IComponent";
  private const string COMPONENT_KEY = "Roxy.ImplementIComponent";
  private const string BUFFER_TITLE = "Implement IBufferElement";
  private const string BUFFER_KEY = "Roxy.ImplementIBufferElement";

  public override ImmutableArray<string> FixableDiagnosticIds { get; }
    = [DiagnosticIds.MISSING_COMPONENT_INTERFACE];

  public override FixAllProvider GetFixAllProvider()
    => WellKnownFixAllProviders.BatchFixer;

  public override async Task RegisterCodeFixesAsync(CodeFixContext context) {
    if (await TypeTarget.FindAsync(context).ConfigureAwait(false) is not { } target) {
      return;
    }

    var isBuffer = KnownTypes.HasAttribute(target.Symbol, KnownTypes.BUFFER_ELEMENT_ATTRIBUTE);
    if (target.NameOf(isBuffer
          ? KnownTypes.BUFFER_ELEMENT_INTERFACE
          : KnownTypes.COMPONENT_INTERFACE) is not { } name) {
      return;
    }

    var document = context.Document;
    context.RegisterCodeFix(CodeAction.Create(isBuffer ? BUFFER_TITLE : COMPONENT_TITLE,
        _ => Task.FromResult(document.WithSyntaxRoot(target.Root.ReplaceNode(target.Declaration,
          Declarations.AddBaseType(target.Declaration, name)))), isBuffer ? BUFFER_KEY : COMPONENT_KEY),
      context.Diagnostics);
  }
}

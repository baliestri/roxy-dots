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
///   Marks a struct that implements <c>IComponent</c>: as a buffer element when it implements
///   <c>IBufferElement</c>, as a component when it declares instance fields, as a tag when it declares none. Only the
///   marker that yields a valid declaration is offered.
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(MarkComponentCodeFix))]
[Shared]
public sealed class MarkComponentCodeFix : CodeFixProvider {
  private const string BUFFER_TITLE = "Mark as [BufferElement]";
  private const string BUFFER_KEY = "Roxy.MarkBufferElement";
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

    var (attribute, title, key) = MarkerOf(target.Symbol);
    if (target.NameOf(attribute, true) is not { } name) {
      return;
    }

    var document = context.Document;
    context.RegisterCodeFix(CodeAction.Create(title,
      _ => Task.FromResult(document.WithSyntaxRoot(target.Root.ReplaceNode(target.Declaration,
        Declarations.AddAttribute(target.Declaration, name, Declarations.EndOfLineOf(target.Root))))),
      key), context.Diagnostics);
  }

  private static (string Attribute, string Title, string Key) MarkerOf(INamedTypeSymbol type) {
    if (KnownTypes.Implements(type, KnownTypes.BUFFER_ELEMENT_INTERFACE)) {
      return (KnownTypes.BUFFER_ELEMENT_ATTRIBUTE, BUFFER_TITLE, BUFFER_KEY);
    }

    foreach (var member in type.GetMembers())
      if (member is IFieldSymbol { IsStatic: false }) {
        return (KnownTypes.COMPONENT_ATTRIBUTE, COMPONENT_TITLE, COMPONENT_KEY);
      }

    return (KnownTypes.TAG_ATTRIBUTE, TAG_TITLE, TAG_KEY);
  }
}

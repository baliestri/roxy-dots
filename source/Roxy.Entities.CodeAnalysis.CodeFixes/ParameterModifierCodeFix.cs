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
///   Changes how a parameter of Execute is passed: a component or a resource by <c>in</c> or by <c>ref</c>, and
///   an input by <c>in</c>. Only the parameter modifier changes; a body that then assigns to an <c>in</c>
///   parameter is reported by the compiler.
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(ParameterModifierCodeFix))]
[Shared]
public sealed class ParameterModifierCodeFix : CodeFixProvider {
  private const string COMPONENT_IN_TITLE = "Pass the component by in";
  private const string COMPONENT_IN_KEY = "Roxy.PassByIn";
  private const string COMPONENT_REF_TITLE = "Pass the component by ref";
  private const string COMPONENT_REF_KEY = "Roxy.PassByRef";
  private const string INPUT_TITLE = "Pass the input by in";
  private const string INPUT_KEY = "Roxy.InputByIn";
  private const string RESOURCE_IN_TITLE = "Pass the resource by in";
  private const string RESOURCE_IN_KEY = "Roxy.ResourceByIn";
  private const string RESOURCE_REF_TITLE = "Pass the resource by ref";
  private const string RESOURCE_REF_KEY = "Roxy.ResourceByRef";

  public override ImmutableArray<string> FixableDiagnosticIds { get; }
    = [DiagnosticIds.COMPONENT_BY_VALUE, DiagnosticIds.INVALID_INPUT, DiagnosticIds.INVALID_RESOURCE];

  public override FixAllProvider GetFixAllProvider()
    => WellKnownFixAllProviders.BatchFixer;

  public override async Task RegisterCodeFixesAsync(CodeFixContext context) {
    var cancellationToken = context.CancellationToken;
    var root = await context.Document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
    var parameter = root?.FindToken(context.Span.Start).Parent?.AncestorsAndSelf().OfType<ParameterSyntax>()
      .FirstOrDefault();
    if (root is null ||
        parameter?.Type is null) {
      return;
    }

    var model = await context.Document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);
    var symbol = model?.GetDeclaredSymbol(parameter, cancellationToken);
    foreach (var diagnostic in context.Diagnostics)
      switch (diagnostic.Id) {
        case DiagnosticIds.COMPONENT_BY_VALUE:
          Register(context, root, parameter, diagnostic, SyntaxKind.InKeyword, COMPONENT_IN_TITLE, COMPONENT_IN_KEY);
          Register(context, root, parameter, diagnostic, SyntaxKind.RefKeyword, COMPONENT_REF_TITLE,
            COMPONENT_REF_KEY);
          break;
        // The modifier alone only helps when the type is already acceptable as an input.
        case DiagnosticIds.INVALID_INPUT when symbol is { RefKind: not RefKind.In, Type.IsUnmanagedType: true } &&
                                              ComponentClassifier.IsAtLeastAsAccessibleAs(symbol.Type,
                                                symbol.ContainingType):
          Register(context, root, parameter, diagnostic, SyntaxKind.InKeyword, INPUT_TITLE, INPUT_KEY);
          break;
        // Likewise for a resource, which additionally cannot be an input at the same time.
        case DiagnosticIds.INVALID_RESOURCE when symbol is { Type.IsUnmanagedType: true } &&
                                                 !KnownTypes.HasAttribute(symbol, KnownTypes.INPUT_ATTRIBUTE):
          Register(context, root, parameter, diagnostic, SyntaxKind.InKeyword, RESOURCE_IN_TITLE, RESOURCE_IN_KEY);
          Register(context, root, parameter, diagnostic, SyntaxKind.RefKeyword, RESOURCE_REF_TITLE,
            RESOURCE_REF_KEY);
          break;
      }
  }

  private static void Register(CodeFixContext context, SyntaxNode root, ParameterSyntax parameter,
    Diagnostic diagnostic, SyntaxKind modifier, string title, string key) {
    var document = context.Document;
    context.RegisterCodeFix(CodeAction.Create(title,
      _ => Task.FromResult(document.WithSyntaxRoot(root.ReplaceNode(parameter, WithModifier(parameter, modifier)))),
      key), diagnostic);
  }

  // The new modifier replaces any existing ones and takes the place of the first token after the attributes.
  private static ParameterSyntax WithModifier(ParameterSyntax parameter, SyntaxKind modifier) {
    var type = parameter.Type!;
    var hasModifiers = parameter.Modifiers.Count != 0;
    var leading = hasModifiers ? parameter.Modifiers[0].LeadingTrivia : type.GetLeadingTrivia();
    var token = SyntaxFactory.Token(leading, modifier, SyntaxFactory.TriviaList(SyntaxFactory.Space));
    return parameter.WithModifiers(SyntaxFactory.TokenList(token))
      .WithType(hasModifiers ? type : type.WithLeadingTrivia(SyntaxTriviaList.Empty));
  }
}

// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;
using Roxy.Entities.CodeAnalysis.Classification;
using Roxy.Entities.CodeAnalysis.Models;
using Roxy.Entities.CodeAnalysis.Templates;

namespace Roxy.Entities.CodeAnalysis;

/// <summary>
///   Coordinates the generation pipelines. Invalid declarations produce no output here; the analyzers report them.
/// </summary>
[Generator(LanguageNames.CSharp)]
public sealed class RoxyGenerator : IIncrementalGenerator {
  public void Initialize(IncrementalGeneratorInitializationContext context) {
    RegisterModule(context);
    RegisterSystems(context);
  }

  // A record struct is a record declaration, not a struct one; a record class is never valid here.
  private static bool IsStruct(SyntaxNode node)
    => node.IsKind(SyntaxKind.StructDeclaration) || node.IsKind(SyntaxKind.RecordStructDeclaration);

  // One output per system: editing a system regenerates only its own runner.
  private static void RegisterSystems(IncrementalGeneratorInitializationContext context) {
    var systems = context.SyntaxProvider.ForAttributeWithMetadataName(KnownTypes.SYSTEM_ATTRIBUTE,
        static (node, _) => IsStruct(node),
        static (syntax, cancellationToken)
          => SystemClassifier.Classify((INamedTypeSymbol)syntax.TargetSymbol, cancellationToken).Model)
      .Where(static model => model is not null)
      .Select(static (model, _) => model!);
    context.RegisterSourceOutput(systems, static (output, system) => output.AddSource(
      system.HintName + ".Runner.g.cs",
      SourceText.From(TemplateRenderer.Render(TemplateRenderer.RUNNER, RunnerTemplateModel.Create(system)),
        Encoding.UTF8)));
  }

  private static void RegisterModule(IncrementalGeneratorInitializationContext context) {
    var modules = context.SyntaxProvider.ForAttributeWithMetadataName(KnownTypes.MODULE_ATTRIBUTE,
        static (node, _) => IsStruct(node),
        static (syntax, cancellationToken)
          => ModuleClassifier.Classify((INamedTypeSymbol)syntax.TargetSymbol, cancellationToken).Model)
      .Where(static model => model is not null)
      .Select(static (model, _) => model!)
      .Collect()
      .Select(static (items, _) => new EquatableArray<ModuleModel>(items));
    var components = LocalComponents(context, KnownTypes.COMPONENT_ATTRIBUTE);
    var tags = LocalComponents(context, KnownTypes.TAG_ATTRIBUTE);
    var buffers = LocalComponents(context, KnownTypes.BUFFER_ELEMENT_ATTRIBUTE);
    var formerNames = LocalFormerNames(context);
    context.RegisterSourceOutput(modules.Combine(components).Combine(tags).Combine(buffers).Combine(formerNames),
      static (output, input) =>
      {
        var ((((declared, localComponents), localTags), localBuffers), localNames) = input;
        // Zero modules means manual registration; more than one is an error reported by the analyzer.
        if (declared.Count != 1) {
          return;
        }

        var module = declared[0];
        var registrations = new SortedDictionary<string, ComponentModel>(StringComparer.Ordinal);
        foreach (var item in localComponents) registrations[item.TypeName] = item;
        foreach (var item in localTags) registrations[item.TypeName] = item;
        foreach (var item in localBuffers) registrations[item.TypeName] = item;
        foreach (var item in module.Listed) registrations[item.TypeName] = item;
        output.AddSource(module.HintName + ".Module.g.cs",
          SourceText.From(
            TemplateRenderer.Render(TemplateRenderer.MODULE,
              ModuleTemplateModel.Create(module, registrations.Values, localNames)),
            Encoding.UTF8));
      });
  }

  private static IncrementalValueProvider<EquatableArray<FormerNameModel>> LocalFormerNames(
    IncrementalGeneratorInitializationContext context)
    => context.SyntaxProvider.ForAttributeWithMetadataName(KnownTypes.FORMER_NAME_ATTRIBUTE,
        static (node, _) => IsStruct(node),
        static (syntax, _) => new EquatableArray<FormerNameModel>(
          FormerNameClassifier.Classify((INamedTypeSymbol)syntax.TargetSymbol).Calls))
      .SelectMany(static (calls, _) => calls)
      .Collect()
      .Select(static (items, _) => new EquatableArray<FormerNameModel>(items));

  // Open generic definitions are never registered on their own; closed types are listed on the module.
  private static IncrementalValueProvider<EquatableArray<ComponentModel>> LocalComponents(
    IncrementalGeneratorInitializationContext context, string attribute)
    => context.SyntaxProvider.ForAttributeWithMetadataName(attribute,
        static (node, _) => IsStruct(node),
        static (syntax, _) =>
        {
          var type = (INamedTypeSymbol)syntax.TargetSymbol;
          if (type.IsGenericType ||
              ComponentClassifier.Classify(type).Model is not { } model) {
            return null;
          }

          return model.IsTag
            ? model
            : model with { References = EntityReferences.Of(type, type.ContainingAssembly, out var _) };
        })
      .Where(static model => model is not null)
      .Select(static (model, _) => model!)
      .Collect()
      .Select(static (items, _) => new EquatableArray<ComponentModel>(items));
}

// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Globalization;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using Roxy.Entities.CodeAnalysis.Classification;
using Roxy.Entities.CodeAnalysis.Models;
using Roxy.Entities.CodeAnalysis.Templates;
using Scriban.Runtime;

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

  // One output per system: editing a system regenerates only its own runner.
  private static void RegisterSystems(IncrementalGeneratorInitializationContext context) {
    var systems = context.SyntaxProvider.ForAttributeWithMetadataName(KnownTypes.SYSTEM_ATTRIBUTE,
        static (node, _) => node is StructDeclarationSyntax,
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
        static (node, _) => node is StructDeclarationSyntax,
        static (syntax, cancellationToken)
          => ModuleClassifier.Classify((INamedTypeSymbol)syntax.TargetSymbol, cancellationToken).Model)
      .Where(static model => model is not null)
      .Select(static (model, _) => model!)
      .Collect()
      .Select(static (items, _) => new EquatableArray<ModuleModel>(items));
    var components = LocalComponents(context, KnownTypes.COMPONENT_ATTRIBUTE);
    var tags = LocalComponents(context, KnownTypes.TAG_ATTRIBUTE);
    context.RegisterSourceOutput(modules.Combine(components).Combine(tags), static (output, input) =>
    {
      var ((declared, localComponents), localTags) = input;
      // Zero modules means manual registration; more than one is an error reported by the analyzer.
      if (declared.Count != 1) {
        return;
      }

      var module = declared[0];
      var registrations = new SortedDictionary<string, ComponentModel>(StringComparer.Ordinal);
      foreach (var item in localComponents) registrations[item.TypeName] = item;
      foreach (var item in localTags) registrations[item.TypeName] = item;
      foreach (var item in module.Listed) registrations[item.TypeName] = item;
      var items = new ScriptArray();
      foreach (var item in registrations.Values) {
        var entry = TemplateRenderer.CreateObject();
        entry.SetValue("method", item.IsTag ? "RegisterTag" : "RegisterComponent", true);
        entry.SetValue("type", item.TypeName, true);
        entry.SetValue("display_name", item.DisplayName, true);
        entry.SetValue("layout_hash",
          item.LayoutHash == 0
            ? string.Empty
            : "0x" + item.LayoutHash.ToString("X16", CultureInfo.InvariantCulture) + "UL",
          true);
        items.Add(entry);
      }

      var model = TemplateRenderer.CreateObject();
      model.SetValue("namespace", module.Namespace, true);
      model.SetValue("name", module.Name, true);
      model.SetValue("registrations", items, true);
      output.AddSource(module.HintName + ".Module.g.cs",
        SourceText.From(TemplateRenderer.Render(TemplateRenderer.MODULE, model), Encoding.UTF8));
    });
  }

  // Open generic definitions are never registered on their own; closed types are listed on the module.
  private static IncrementalValueProvider<EquatableArray<ComponentModel>> LocalComponents(
    IncrementalGeneratorInitializationContext context, string attribute)
    => context.SyntaxProvider.ForAttributeWithMetadataName(attribute,
        static (node, _) => node is StructDeclarationSyntax,
        static (syntax, _) =>
        {
          var type = (INamedTypeSymbol)syntax.TargetSymbol;
          return type.IsGenericType ? null : ComponentClassifier.Classify(type).Model;
        })
      .Where(static model => model is not null)
      .Select(static (model, _) => model!)
      .Collect()
      .Select(static (items, _) => new EquatableArray<ComponentModel>(items));
}

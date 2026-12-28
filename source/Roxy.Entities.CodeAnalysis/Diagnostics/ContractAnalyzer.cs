// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Collections.Concurrent;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Roxy.Entities.CodeAnalysis.Classification;
using Roxy.Entities.CodeAnalysis.Models;

namespace Roxy.Entities.CodeAnalysis.Diagnostics;

/// <summary>
///   Reports contract errors using the same pure classification as the generator, so a declaration the generator
///   skips always has a diagnostic explaining why. Warnings and suggestions about valid declarations come from
///   the same classification and never affect generation.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ContractAnalyzer : DiagnosticAnalyzer {
  // The structural call rule needs operation analysis and is reported by its own analyzer.
  public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = [
    .. Descriptors.All.Where(static descriptor
      => !string.Equals(descriptor.Id, DiagnosticIds.STRUCTURAL_CALL, StringComparison.Ordinal))
  ];

  public override void Initialize(AnalysisContext context) {
    context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
    context.EnableConcurrentExecution();
    context.RegisterCompilationStartAction(static start =>
    {
      // Without the runtime in the compilation there is no contract to check.
      if (start.Compilation.GetTypeByMetadataName(KnownTypes.COMPONENT_INTERFACE) is null) {
        return;
      }

      var modules = new ConcurrentBag<INamedTypeSymbol>();
      var inaccessible = new ConcurrentBag<INamedTypeSymbol>();
      var deferred = new ConcurrentBag<Violation>();
      start.RegisterSymbolAction(symbol => AnalyzeType(symbol, modules, inaccessible, deferred), SymbolKind.NamedType);
      var unnamed = new ConcurrentBag<INamedTypeSymbol>();
      var migrated = new ConcurrentBag<ISymbol>();
      start.RegisterSymbolAction(symbol => AnalyzeFormerNames(symbol, unnamed, deferred), SymbolKind.NamedType);
      start.RegisterOperationAction(operation => FindMigrated(operation, migrated), OperationKind.Invocation);
      start.RegisterCompilationEndAction(end =>
      {
        // Without a module nothing is registered by generated code, so private components are legitimate, and nothing
        // reads a former name.
        if (modules.IsEmpty) {
          return;
        }

        ReportAssemblyRules(end, modules, inaccessible, deferred);
        ReportUnnamed(end, unnamed, migrated);
      });
    });
  }

  private static void AnalyzeType(SymbolAnalysisContext context, ConcurrentBag<INamedTypeSymbol> modules,
    ConcurrentBag<INamedTypeSymbol> inaccessible, ConcurrentBag<Violation> deferred) {
    var type = (INamedTypeSymbol)context.Symbol;
    var component = ComponentClassifier.Classify(type);
    Report(context, component.Violations);
    if (component.IsInaccessible) {
      inaccessible.Add(type);
    }

    if (component.Model is { IsTag: false } &&
        !type.IsGenericType) {
      EntityReferences.Of(type, type.ContainingAssembly, out var unreachable);
      if (unreachable is not null) {
        deferred.Add(new Violation(DiagnosticIds.UNMAPPED_REFERENCE, type.Locations[0], unreachable));
      }
    }

    var system = SystemClassifier.Classify(type, context.CancellationToken);
    Report(context, system.Violations);
    Report(context, system.Advisories);
    foreach (var violation in ModuleClassifier.Classify(type, context.CancellationToken).Violations)
      if (violation.Id is DiagnosticIds.UNMAPPED_REFERENCE or DiagnosticIds.INACCESSIBLE_COMPONENT) {
        deferred.Add(violation);
      }
      else {
        Report(context, [violation]);
      }

    if (KnownTypes.HasAttribute(type, KnownTypes.MODULE_ATTRIBUTE)) {
      modules.Add(type);
    }
  }

  private static void AnalyzeFormerNames(SymbolAnalysisContext context, ConcurrentBag<INamedTypeSymbol> unnamed,
    ConcurrentBag<Violation> deferred) {
    var type = (INamedTypeSymbol)context.Symbol;
    var formerNames = FormerNameClassifier.Classify(type);
    if (formerNames.Violation is { } violation) {
      deferred.Add(violation);
    }

    if (formerNames.IsUnnamed) {
      unnamed.Add(type);
    }
  }

  // An application can declare the migration on the runtime builder instead, and give the name there.
  private static void FindMigrated(OperationAnalysisContext context, ConcurrentBag<ISymbol> migrated) {
    var method = ((IInvocationOperation)context.Operation).TargetMethod;
    if (method.Name is "MigrateComponent" or "MigrateResource" &&
        KnownTypes.Is(method.ContainingType, KnownTypes.RUNTIME_BUILDER)) {
      migrated.Add(method.TypeArguments[0].OriginalDefinition);
    }
  }

  private static void ReportUnnamed(CompilationAnalysisContext context, ConcurrentBag<INamedTypeSymbol> unnamed,
    ConcurrentBag<ISymbol> migrated) {
    foreach (var type in unnamed)
      if (!migrated.Contains(type, SymbolEqualityComparer.Default)) {
        context.ReportDiagnostic(Diagnostic.Create(Descriptors.Get(DiagnosticIds.MISSING_FORMER_NAME),
          type.Locations[0], type.Name));
      }
  }

  // Rules that depend on every declaration of the assembly are decided once, at the end of the compilation.
  private static void ReportAssemblyRules(CompilationAnalysisContext context, ConcurrentBag<INamedTypeSymbol> modules,
    ConcurrentBag<INamedTypeSymbol> inaccessible, ConcurrentBag<Violation> deferred) {
    var ordered = modules.Where(static module => module.Locations.Length != 0)
      .OrderBy(static module => module.Locations[0].SourceTree?.FilePath, StringComparer.Ordinal)
      .ThenBy(static module => module.Locations[0].SourceSpan.Start).ToImmutableArray();
    foreach (var extra in ordered.Skip(1))
      context.ReportDiagnostic(Diagnostic.Create(Descriptors.Get(DiagnosticIds.MULTIPLE_MODULES),
        extra.Locations[0], extra.Name));

    foreach (var type in inaccessible)
      if (type.Locations.Length != 0 &&
          !type.IsImplicitlyDeclared) {
        context.ReportDiagnostic(Diagnostic.Create(Descriptors.Get(DiagnosticIds.INACCESSIBLE_COMPONENT),
          type.Locations[0], type.Name));
      }

    foreach (var violation in deferred)
      context.ReportDiagnostic(Diagnostic.Create(Descriptors.Get(violation.Id), violation.Location,
        violation.Subject));
  }

  private static void Report(SymbolAnalysisContext context, ImmutableArray<Violation> violations) {
    foreach (var violation in violations)
      context.ReportDiagnostic(Diagnostic.Create(Descriptors.Get(violation.Id), violation.Location,
        violation.Subject));
  }
}

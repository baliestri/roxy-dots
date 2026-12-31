// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Collections.Concurrent;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Roxy.Entities.CodeAnalysis.Classification;

namespace Roxy.Entities.CodeAnalysis.Diagnostics;

/// <summary>
///   Warns about structural changes written directly in the Execute of a system. A runner holds access to its
///   World while Execute runs, so such a call fails at run time when it targets that World. Calls made through
///   other methods are not followed; run-time exclusivity remains the protection there.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class StructuralCallAnalyzer : DiagnosticAnalyzer {
  private const string EXECUTE = "Execute";
  private const string PLAYBACK = "Playback";

  public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; }
    = [Descriptors.Get(DiagnosticIds.STRUCTURAL_CALL)];

  public override void Initialize(AnalysisContext context) {
    context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
    context.EnableConcurrentExecution();
    context.RegisterCompilationStartAction(static start =>
    {
      if (start.Compilation.GetTypeByMetadataName(KnownTypes.WORLD) is null) {
        return;
      }

      var systems = new ConcurrentDictionary<INamedTypeSymbol, bool>(SymbolEqualityComparer.Default);
      start.RegisterOperationAction(operation => AnalyzeInvocation(operation, systems), OperationKind.Invocation);
    });
  }

  private static void AnalyzeInvocation(OperationAnalysisContext context,
    ConcurrentDictionary<INamedTypeSymbol, bool> systems) {
    var target = ((IInvocationOperation)context.Operation).TargetMethod;
    if (!IsStructural(target) ||
        FindEnclosingMethod(context.ContainingSymbol) is not {
          MethodKind: MethodKind.Ordinary, Name: EXECUTE, ContainingType: { } type
        }) {
      return;
    }

    var cancellationToken = context.CancellationToken;
    // An invalid system already carries its own error and has no runner that could hold access.
    if (systems.GetOrAdd(type,
          candidate => SystemClassifier.Classify(candidate, cancellationToken).Model is not null)) {
      context.ReportDiagnostic(Diagnostic.Create(Descriptors.Get(DiagnosticIds.STRUCTURAL_CALL),
        context.Operation.Syntax.GetLocation(), target.ContainingType.Name + "." + target.Name));
    }
  }

  private static bool IsStructural(IMethodSymbol method) {
    if (KnownTypes.Is(method.ContainingType, KnownTypes.WORLD)) {
      // Creating, replacing, and removing a resource need the same exclusive access as entity changes.
      return method.Name is "Create" or "Clone" or "CloneMany" or "Destroy" or "Add" or "AddBuffer" or "Remove"
        or "SetResource" or "RemoveResource";
    }

    if (KnownTypes.Is(method.ContainingType, KnownTypes.ENTITY_BLUEPRINT)) {
      return method.Name is "Create" or "CreateMany";
    }

    return string.Equals(method.Name, PLAYBACK, StringComparison.Ordinal) &&
           KnownTypes.Is(method.ContainingType, KnownTypes.COMMAND_BUFFER);
  }

  // Lambdas and local functions written inside Execute still belong to it.
  private static IMethodSymbol? FindEnclosingMethod(ISymbol? symbol) {
    while (symbol is IMethodSymbol { MethodKind: MethodKind.LocalFunction or MethodKind.AnonymousFunction })
      symbol = symbol.ContainingSymbol;

    return symbol as IMethodSymbol;
  }
}

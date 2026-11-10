// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under zlib license.
// See the LICENSE file in the repository root for full license text.

using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Roxy.Entities.CodeAnalysis.Models;

namespace Roxy.Entities.CodeAnalysis.Classification;

/// <summary>Pure classification shared by the generator and the analyzers.</summary>
internal static class ModuleClassifier {
  internal static ModuleClassification Classify(INamedTypeSymbol type, CancellationToken cancellationToken) {
    var location = type.Locations.Length == 0 ? Location.None : type.Locations[0];
    var isModule = KnownTypes.HasAttribute(type, KnownTypes.MODULE_ATTRIBUTE);
    var listed = ImmutableArray.CreateBuilder<ComponentModel>();
    var registers = false;
    foreach (var attribute in type.GetAttributes()) {
      if (!KnownTypes.Is(attribute.AttributeClass, KnownTypes.REGISTERS_ATTRIBUTE)) {
        continue;
      }

      registers = true;
      if (attribute.AttributeClass!.TypeArguments[0] is INamedTypeSymbol argument &&
          ComponentClassifier.Classify(argument).Model is { } model) {
        listed.Add(model);
      }
    }

    if (!isModule) {
      return registers
        ? Invalid(DiagnosticIds.REGISTERS_WITHOUT_MODULE, location, type)
        : new ModuleClassification(null, ImmutableArray<Violation>.Empty);
    }

    if (type.TypeKind != TypeKind.Struct ||
        type.IsGenericType ||
        type.ContainingType is not null ||
        !IsPartial(type, cancellationToken)) {
      return Invalid(DiagnosticIds.INVALID_MODULE_SHAPE, location, type);
    }

    var containingNamespace = type.ContainingNamespace.IsGlobalNamespace
      ? string.Empty
      : type.ContainingNamespace.ToDisplayString();
    var hintName = containingNamespace.Length == 0 ? type.Name : containingNamespace + "." + type.Name;
    return new ModuleClassification(
      new ModuleModel(containingNamespace, type.Name, hintName,
        new EquatableArray<ComponentModel>(listed.ToImmutable())),
      ImmutableArray<Violation>.Empty);
  }

  private static bool IsPartial(INamedTypeSymbol type, CancellationToken cancellationToken) {
    foreach (var reference in type.DeclaringSyntaxReferences)
      if (reference.GetSyntax(cancellationToken) is TypeDeclarationSyntax declaration &&
          declaration.Modifiers.Any(SyntaxKind.PartialKeyword)) {
        return true;
      }

    return false;
  }

  private static ModuleClassification Invalid(string id, Location location, INamedTypeSymbol type)
    => new(null, ImmutableArray.Create(new Violation(id, location, type.Name)));
}

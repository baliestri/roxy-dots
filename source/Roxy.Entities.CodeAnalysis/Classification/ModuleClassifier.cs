// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Roxy.Entities.CodeAnalysis.Models;

namespace Roxy.Entities.CodeAnalysis.Classification;

/// <summary>Pure classification shared by the generator and the analyzers.</summary>
internal static class ModuleClassifier {
  internal static ModuleClassification Classify(INamedTypeSymbol type, CancellationToken cancellationToken) {
    var location = type.Locations.Length == 0 ? Location.None : type.Locations[0];
    var isModule = KnownTypes.HasAttribute(type, KnownTypes.MODULE_ATTRIBUTE);
    var listed = ImmutableArray.CreateBuilder<ComponentModel>();
    var resources = ImmutableArray.CreateBuilder<ResourceModel>();
    var formerNames = ImmutableArray.CreateBuilder<FormerNameModel>();
    var violations = ImmutableArray.CreateBuilder<Violation>();
    var registers = ReadRegistrations(type, location, listed, resources, formerNames, violations);
    var drops = ReadDrops(type, formerNames);
    if (!isModule) {
      return registers || drops
        ? Invalid(DiagnosticIds.REGISTERS_WITHOUT_MODULE, location, type)
        : new ModuleClassification(null, ImmutableArray<Violation>.Empty);
    }

    // The generated declaration is in another file, so it would declare a different type than a file-local one.
    if (type.TypeKind != TypeKind.Struct ||
        type.IsGenericType ||
        type.IsFileLocal ||
        type.ContainingType is not null ||
        !KnownTypes.IsPartial(type, cancellationToken)) {
      return Invalid(DiagnosticIds.INVALID_MODULE_SHAPE, location, type);
    }

    var containingNamespace = type.ContainingNamespace.IsGlobalNamespace
      ? string.Empty
      : type.ContainingNamespace.ToDisplayString();
    var hintName = containingNamespace.Length == 0 ? type.Name : containingNamespace + "." + type.Name;
    return new ModuleClassification(
      new ModuleModel(containingNamespace, KnownTypes.KeywordOf(type), type.Name, hintName,
        new EquatableArray<ComponentModel>(listed.ToImmutable()),
        new EquatableArray<ResourceModel>(resources.ToImmutable()),
        new EquatableArray<FormerNameModel>(formerNames.ToImmutable())),
      violations.ToImmutable());
  }

  // Returns whether the type carries any registration attribute, valid or not.
  private static bool ReadRegistrations(INamedTypeSymbol type, Location location,
    ImmutableArray<ComponentModel>.Builder listed, ImmutableArray<ResourceModel>.Builder resources,
    ImmutableArray<FormerNameModel>.Builder formerNames, ImmutableArray<Violation>.Builder violations) {
    var registers = false;
    foreach (var attribute in type.GetAttributes()) {
      var isResource = KnownTypes.Is(attribute.AttributeClass, KnownTypes.REGISTERS_RESOURCE_ATTRIBUTE);
      if (!isResource &&
          !KnownTypes.Is(attribute.AttributeClass, KnownTypes.REGISTERS_ATTRIBUTE)) {
        continue;
      }

      registers = true;
      if (attribute.AttributeClass!.TypeArguments[0] is not INamedTypeSymbol argument) {
        continue;
      }

      // A component that is also registered on its own is reported on its declaration instead.
      var isReported = isResource || !ComponentClassifier.IsRegisteredLocally(argument, type.ContainingAssembly);
      if (!ComponentClassifier.IsAccessibleFromAssembly(argument)) {
        if (isReported) {
          violations.Add(new Violation(DiagnosticIds.INACCESSIBLE_COMPONENT, LocationOf(attribute, location),
            argument.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat)));
        }

        continue;
      }

      string? unreachable = null;
      if (isResource) {
        if (argument.IsUnmanagedType &&
            attribute.ConstructorArguments is [{ Value: string name }]) {
          resources.Add(new ResourceModel(argument.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
            SymbolDisplay.FormatLiteral(name, true), LayoutHash.Of(argument),
            EntityReferences.Of(argument, type.ContainingAssembly, out unreachable)));
          formerNames.AddRange(FormerNameClassifier.Renames(argument, true));
        }
      }
      else if (ComponentClassifier.Classify(argument).Model is { } model) {
        listed.Add(model with { References = EntityReferences.Of(argument, type.ContainingAssembly, out unreachable) });
        formerNames.AddRange(FormerNameClassifier.Renames(argument, false));
      }

      if (unreachable is not null && isReported) {
        violations.Add(new Violation(DiagnosticIds.UNMAPPED_REFERENCE, LocationOf(attribute, location), unreachable));
      }
    }

    return registers;
  }

  private static Location LocationOf(AttributeData attribute, Location fallback)
    => attribute.ApplicationSyntaxReference is { } reference
      ? reference.SyntaxTree.GetLocation(reference.Span)
      : fallback;

  // Returns whether the type drops any name, valid or not.
  private static bool ReadDrops(INamedTypeSymbol type, ImmutableArray<FormerNameModel>.Builder formerNames) {
    var drops = false;
    foreach (var attribute in type.GetAttributes()) {
      var isResource = KnownTypes.Is(attribute.AttributeClass, KnownTypes.DROPS_RESOURCE_ATTRIBUTE);
      if (!isResource &&
          !KnownTypes.Is(attribute.AttributeClass, KnownTypes.DROPS_COMPONENT_ATTRIBUTE)) {
        continue;
      }

      drops = true;
      if (attribute.ConstructorArguments is [{ Value: string name }]) {
        formerNames.Add(new FormerNameModel(isResource ? "DropResource" : "DropComponent", string.Empty,
          SymbolDisplay.FormatLiteral(name, true)));
      }
    }

    return drops;
  }

  private static ModuleClassification Invalid(string id, Location location, INamedTypeSymbol type)
    => new(null, ImmutableArray.Create(new Violation(id, location, type.Name)));
}

// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Roxy.Entities.CodeAnalysis.Models;

namespace Roxy.Entities.CodeAnalysis.Classification;

/// <summary>Pure classification of the former names of a type, shared by the generator and the analyzers.</summary>
internal static class FormerNameClassifier {
  private readonly static FormerNameClassification _nothing = new(ImmutableArray<FormerNameModel>.Empty, null, false);

  /// <summary>Classifies a type declared in the assembly of the module.</summary>
  internal static FormerNameClassification Classify(INamedTypeSymbol type) {
    if (type.TypeKind != TypeKind.Struct) {
      return _nothing;
    }

    var isNamed = KnownTypes.HasAttribute(type, KnownTypes.FORMER_NAME_ATTRIBUTE);
    var targets = type.AllInterfaces
      .Where(static candidate => KnownTypes.Is(candidate, KnownTypes.MIGRATES_TO_INTERFACE))
      .Select(static candidate => candidate.TypeArguments[0]).ToImmutableArray();
    if (targets.IsEmpty) {
      return isNamed ? ClassifyRename(type) : _nothing;
    }

    if (!isNamed) {
      return _nothing with { IsUnnamed = true };
    }

    return ProblemOfOldVersion(type, targets) is { } problem
      ? Unusable(type, problem)
      : ClassifyMigration(type, targets[0]);
  }

  /// <summary>The calls for a type that keeps its fields: one for each former name it has.</summary>
  internal static ImmutableArray<FormerNameModel> Renames(INamedTypeSymbol type, bool isResource) {
    var method = isResource ? "RenameResource" : "RenameComponent";
    var types = "<" + NameOf(type) + ">";
    return [.. FormerNames(type).Select(former => new FormerNameModel(method, types, former.Name))];
  }

  private static FormerNameClassification ClassifyRename(INamedTypeSymbol type) {
    if (FormerNames(type).Any(static former => former.WithoutHash)) {
      return Unusable(type, "WithoutHash is only for a struct that implements IMigratesTo<T>");
    }

    // A generic type has no name of its own; the module renames the closed ones it lists.
    if (type.IsGenericType) {
      return _nothing;
    }

    if (IsComponent(type)) {
      // An invalid component has an error of its own.
      return ComponentClassifier.Classify(type).Model is null
        ? _nothing
        : _nothing with { Calls = Renames(type, false) };
    }

    if (!type.IsUnmanagedType) {
      return Unusable(type, "it is not unmanaged");
    }

    return IsAccessible(type)
      ? _nothing with { Calls = Renames(type, true) }
      : Unusable(type, "it is not accessible to the module; make it at least internal");
  }

  private static FormerNameClassification ClassifyMigration(INamedTypeSymbol type, ITypeSymbol target) {
    var isComponent = false;
    if (target is INamedTypeSymbol named &&
        IsComponent(named)) {
      if (ComponentClassifier.Classify(named).Model is not { } component) {
        // The error of the component is enough.
        return _nothing;
      }

      if (component.IsTag) {
        return Unusable(type, "it converts to '" + target.Name + "', which is a tag and has no value");
      }

      isComponent = true;
    }

    var method = isComponent ? "MigrateComponent" : "MigrateResource";
    var types = "<" + NameOf(type) + ", " + NameOf(target) + ">";
    var hash = LayoutHash.Of(type);
    return _nothing with {
      Calls = [
        .. FormerNames(type).Select(former
          => new FormerNameModel(method, types, former.Name, hash, former.WithoutHash))
      ]
    };
  }

  private static string? ProblemOfOldVersion(INamedTypeSymbol type, ImmutableArray<ITypeSymbol> targets) {
    if (type.IsGenericType) {
      return "it is generic, so its fields are not known";
    }

    if (targets.Length > 1) {
      return "it implements IMigratesTo<T> more than once";
    }

    var target = targets[0];
    if (SymbolEqualityComparer.Default.Equals(target, type)) {
      return "it converts to itself";
    }

    if (IsComponent(type)) {
      return "it is also a component or tag; keep the old version in a struct of its own";
    }

    if (!type.IsUnmanagedType) {
      return "it is not unmanaged";
    }

    if (target is not INamedTypeSymbol named) {
      return null;
    }

    if (!IsComponent(named) &&
        KnownTypes.Implements(named, KnownTypes.MIGRATES_TO_INTERFACE)) {
      return "it converts to '" + named.Name + "', which is another old version; convert it to the current type";
    }

    if (!IsAccessible(type)) {
      return "it is not accessible to the module; make it at least internal";
    }

    // An inaccessible component is reported on its own declaration.
    return IsComponent(named) || IsAccessible(named)
      ? null
      : "it converts to '" + named.Name + "', which is not accessible to the module; make it at least internal";
  }

  private static IEnumerable<(string Name, bool WithoutHash)> FormerNames(INamedTypeSymbol type) {
    foreach (var attribute in type.GetAttributes())
      if (KnownTypes.Is(attribute.AttributeClass, KnownTypes.FORMER_NAME_ATTRIBUTE) &&
          attribute.ConstructorArguments is [{ Value: string name }]) {
        yield return (SymbolDisplay.FormatLiteral(name, true),
          attribute.NamedArguments.Any(static argument => argument is { Key: "WithoutHash", Value.Value: true }));
      }
  }

  private static bool IsComponent(INamedTypeSymbol type)
    => KnownTypes.Implements(type, KnownTypes.COMPONENT_INTERFACE) ||
       KnownTypes.HasAttribute(type, KnownTypes.COMPONENT_ATTRIBUTE) ||
       KnownTypes.HasAttribute(type, KnownTypes.TAG_ATTRIBUTE);

  // A file-local type counts as internal, but generated code is in another file.
  private static bool IsAccessible(INamedTypeSymbol type) {
    for (var current = type; current is not null; current = current.ContainingType)
      if (current.IsFileLocal) {
        return false;
      }

    return ComponentClassifier.IsAccessibleFromAssembly(type);
  }

  private static string NameOf(ITypeSymbol type)
    => type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);

  private static FormerNameClassification Unusable(INamedTypeSymbol type, string problem)
    => _nothing with {
      Violation = new Violation(DiagnosticIds.UNUSABLE_FORMER_NAME, type.Locations[0],
        "'" + type.Name + "': " + problem)
    };
}

// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Roxy.Entities.CodeAnalysis.Models;

namespace Roxy.Entities.CodeAnalysis.Classification;

/// <summary>Pure classification shared by the generator and the analyzers.</summary>
internal static class ComponentClassifier {
  /// <summary>The 16 KiB chunk payload minus the entity column of a single row.</summary>
  private const long MAX_COMPONENT_BYTES = 16_384 - 16;

  private readonly static ComponentClassification _notAComponent = new(null, ImmutableArray<Violation>.Empty, false);

  internal static ComponentClassification Classify(INamedTypeSymbol type) {
    var isComponent = KnownTypes.HasAttribute(type, KnownTypes.COMPONENT_ATTRIBUTE);
    var isTag = KnownTypes.HasAttribute(type, KnownTypes.TAG_ATTRIBUTE);
    var implements = KnownTypes.Implements(type, KnownTypes.COMPONENT_INTERFACE);
    var location = type.Locations.Length == 0 ? Location.None : type.Locations[0];
    if (!isComponent &&
        !isTag) {
      // Only source declarations are asked to carry a marker; referenced types are judged by their exported contract.
      return implements && type.TypeKind == TypeKind.Struct && type.DeclaringSyntaxReferences.Length != 0
        ? Invalid(DiagnosticIds.MISSING_MARKER, location, type)
        : _notAComponent;
    }

    if (isComponent && isTag) {
      return Invalid(DiagnosticIds.CONTRADICTORY_MARKERS, location, type);
    }

    if (!implements) {
      return Invalid(DiagnosticIds.MISSING_COMPONENT_INTERFACE, location, type);
    }

    if (isTag) {
      foreach (var member in type.GetMembers())
        if (member is IFieldSymbol { IsStatic: false }) {
          return Invalid(DiagnosticIds.TAG_WITH_FIELDS, location, type);
        }
    }
    else if (!type.IsUnmanagedType) {
      return Invalid(DiagnosticIds.MANAGED_COMPONENT, location, type);
    }
    else if (type.DeclaringSyntaxReferences.Length != 0 &&
             MinimumSize.Of(type) > MAX_COMPONENT_BYTES) {
      // The size is a lower bound, so a component reported here can never share a chunk with its entity.
      return Invalid(DiagnosticIds.OVERSIZED_COMPONENT, location, type);
    }

    if (!IsAccessibleFromAssembly(type)) {
      return new ComponentClassification(null, ImmutableArray<Violation>.Empty, true);
    }

    var typeName = type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
    return new ComponentClassification(
      new ComponentModel(typeName, typeName.Replace("global::", string.Empty), isTag, isTag ? 0 : LayoutHash.Of(type)),
      ImmutableArray<Violation>.Empty, false);
  }

  /// <summary>True for a component that the module of <paramref name="assembly" /> registers without being asked.</summary>
  internal static bool IsRegisteredLocally(INamedTypeSymbol type, IAssemblySymbol assembly)
    => !type.IsGenericType && SymbolEqualityComparer.Default.Equals(type.ContainingAssembly, assembly);

  private static ComponentClassification Invalid(string id, Location location, INamedTypeSymbol type)
    => new(null, ImmutableArray.Create(new Violation(id, location, type.Name)), false);

  // Generated registration lives in the same assembly, so internal is enough; private and protected are not. A
  // file-local type counts as internal, but generated code is in another file.
  internal static bool IsAccessibleFromAssembly(ITypeSymbol type)
    => !Mentions(type, static part => part.IsFileLocal ||
                                      part.DeclaredAccessibility is Accessibility.Private or Accessibility.Protected
                                        or Accessibility.ProtectedAndInternal);

  /// <summary>
  ///   True when no other file can name the type, because it, a type that contains it, or a type it is built from is
  ///   file-local. Unlike <see cref="IsAccessibleFromAssembly" />, it accepts private types, which code nested in
  ///   another type may reach.
  /// </summary>
  internal static bool IsFileLocal(ITypeSymbol type)
    => Mentions(type, static part => part.IsFileLocal);

  // Looks at every named type that has to be written to name this one.
  private static bool Mentions(ITypeSymbol type, Func<INamedTypeSymbol, bool> predicate)
    => type switch {
      IArrayTypeSymbol array => Mentions(array.ElementType, predicate),
      IPointerTypeSymbol pointer => Mentions(pointer.PointedAtType, predicate),
      IFunctionPointerTypeSymbol { Signature: var signature } => Mentions(signature.ReturnType, predicate) ||
                                                                 signature.Parameters.Any(parameter
                                                                   => Mentions(parameter.Type, predicate)),
      INamedTypeSymbol named => predicate(named) ||
                                named.ContainingType is { } container && Mentions(container, predicate) ||
                                named.TypeArguments.Any(argument => Mentions(argument, predicate)),
      var _ => false
    };
}

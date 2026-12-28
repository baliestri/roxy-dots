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

  /// <summary>What the runtime leaves for the header and the inline elements of a buffer, after the entity column.</summary>
  private const long MAX_BUFFER_BYTES = 16_384 - 64;

  /// <summary>The largest element the runtime accepts, wherever it is stored.</summary>
  private const long MAX_ELEMENT_BYTES = 16_384;

  private const long BUFFER_HEADER_BYTES = 16;
  private const string INLINE_CAPACITY = "InlineCapacity";

  private readonly static ComponentClassification _notAComponent = new(null, ImmutableArray<Violation>.Empty, false);

  internal static ComponentClassification Classify(INamedTypeSymbol type) {
    var isComponent = KnownTypes.HasAttribute(type, KnownTypes.COMPONENT_ATTRIBUTE);
    var isTag = KnownTypes.HasAttribute(type, KnownTypes.TAG_ATTRIBUTE);
    var isBuffer = KnownTypes.HasAttribute(type, KnownTypes.BUFFER_ELEMENT_ATTRIBUTE);
    var implements = KnownTypes.Implements(type, KnownTypes.COMPONENT_INTERFACE);
    var location = type.Locations.Length == 0 ? Location.None : type.Locations[0];
    if (!isComponent &&
        !isTag &&
        !isBuffer) {
      // Only source declarations are asked to carry a marker; referenced types are judged by their exported contract.
      return implements && type.TypeKind == TypeKind.Struct && type.DeclaringSyntaxReferences.Length != 0
        ? Invalid(DiagnosticIds.MISSING_MARKER, location, type)
        : _notAComponent;
    }

    if (isComponent && isTag ||
        isBuffer && (isComponent || isTag)) {
      return Invalid(DiagnosticIds.CONTRADICTORY_MARKERS, location, type);
    }

    var isElement = KnownTypes.Implements(type, KnownTypes.BUFFER_ELEMENT_INTERFACE);
    if (isBuffer ? !isElement : !implements) {
      return Invalid(DiagnosticIds.MISSING_COMPONENT_INTERFACE, location, type);
    }

    var inlineCapacity = isBuffer ? InlineCapacityOf(type) : null;
    if (isElement && !isBuffer ||
        isBuffer && (inlineCapacity < 0 || KnownTypes.Implements(type, KnownTypes.ENABLEABLE_INTERFACE))) {
      return Invalid(DiagnosticIds.INVALID_BUFFER_ELEMENT, location, type);
    }

    if (!isBuffer &&
        KnownTypes.Implements(type, KnownTypes.CLEANUP_INTERFACE) &&
        KnownTypes.Implements(type, KnownTypes.ENABLEABLE_INTERFACE)) {
      return Invalid(DiagnosticIds.ENABLEABLE_CLEANUP, location, type);
    }

    if (FindDataError(type, isTag, isBuffer, inlineCapacity) is { } error) {
      return Invalid(error, location, type);
    }

    if (!IsAccessibleFromAssembly(type)) {
      return new ComponentClassification(null, ImmutableArray<Violation>.Empty, true);
    }

    var typeName = type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
    return new ComponentClassification(
      new ComponentModel(typeName, typeName.Replace("global::", string.Empty), isTag, isTag ? 0 : LayoutHash.Of(type)) {
        IsBuffer = isBuffer,
        InlineCapacity = inlineCapacity
      },
      ImmutableArray<Violation>.Empty, false);
  }

  /// <summary>True for a component that the module of <paramref name="assembly" /> registers without being asked.</summary>
  internal static bool IsRegisteredLocally(INamedTypeSymbol type, IAssemblySymbol assembly)
    => !type.IsGenericType && SymbolEqualityComparer.Default.Equals(type.ContainingAssembly, assembly);

  // The rule that the fields of the type break, if there is one.
  private static string? FindDataError(INamedTypeSymbol type, bool isTag, bool isBuffer, int? inlineCapacity) {
    if (isTag) {
      return type.GetMembers().Any(static member => member is IFieldSymbol { IsStatic: false })
        ? DiagnosticIds.TAG_WITH_FIELDS
        : null;
    }

    if (!type.IsUnmanagedType) {
      return DiagnosticIds.MANAGED_COMPONENT;
    }

    // The size is a lower bound, so a component reported here can never share a chunk with its entity.
    return type.DeclaringSyntaxReferences.Length != 0 && IsOversized(type, isBuffer, inlineCapacity)
      ? DiagnosticIds.OVERSIZED_COMPONENT
      : null;
  }

  // Without a capacity of its own, a buffer has at most 128 bytes of elements in the chunk, so only the size of one
  // element counts.
  private static bool IsOversized(INamedTypeSymbol type, bool isBuffer, int? inlineCapacity) {
    var size = MinimumSize.Of(type);
    return isBuffer
      ? size > MAX_ELEMENT_BYTES ||
        inlineCapacity is > 0 and var capacity && size > (MAX_BUFFER_BYTES - BUFFER_HEADER_BYTES) / capacity
      : size > MAX_COMPONENT_BYTES;
  }

  private static int? InlineCapacityOf(INamedTypeSymbol type) {
    foreach (var attribute in type.GetAttributes())
      if (KnownTypes.Is(attribute.AttributeClass, KnownTypes.BUFFER_ELEMENT_ATTRIBUTE)) {
        foreach (var argument in attribute.NamedArguments)
          if (argument is { Key: INLINE_CAPACITY, Value.Value: int capacity }) {
            return capacity;
          }
      }

    return null;
  }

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

  /// <summary>
  ///   True when everything that can name <paramref name="scope" /> can also name the type, which is what the compiler
  ///   asks of a type in the signature of a public member of <paramref name="scope" />.
  /// </summary>
  internal static bool IsAtLeastAsAccessibleAs(ITypeSymbol type, INamedTypeSymbol scope)
    => !Mentions(type, part => !Covers(part, scope));

  // Whatever can name the scope can name every type that contains it, so one level that is narrow enough will do.
  private static bool Covers(INamedTypeSymbol part, INamedTypeSymbol scope) {
    for (var level = scope; level is not null; level = level.ContainingType)
      if (CoversLevel(part, level)) {
        return true;
      }

    return false;
  }

  private static bool CoversLevel(INamedTypeSymbol part, INamedTypeSymbol level) {
    var accessibility = level.DeclaredAccessibility;
    var sameAssembly = part.ContainingAssembly?.GivesAccessTo(level.ContainingAssembly) == true;
    var inAssembly = sameAssembly &&
                     accessibility is Accessibility.Private or Accessibility.ProtectedAndInternal
                       or Accessibility.Internal;
    var inDerived = accessibility switch {
      // Only code inside the type that contains a private level can name it, and that code may be nested in more types.
      Accessibility.Private => IsInside(level, container => DerivesFrom(container, part.ContainingType)),
      Accessibility.Protected or Accessibility.ProtectedAndInternal => DerivesFrom(level.ContainingType,
        part.ContainingType),
      var _ => false
    };
    return part.DeclaredAccessibility switch {
      Accessibility.Private => accessibility == Accessibility.Private &&
                               IsInside(level, container => IsSame(container, part.ContainingType)),
      Accessibility.ProtectedAndInternal => inAssembly && inDerived,
      Accessibility.Protected => inDerived,
      Accessibility.Internal => inAssembly,
      Accessibility.ProtectedOrInternal => inAssembly || inDerived ||
                                           accessibility == Accessibility.ProtectedOrInternal && sameAssembly &&
                                           DerivesFrom(level.ContainingType, part.ContainingType),
      var _ => true
    };
  }

  private static bool IsInside(INamedTypeSymbol type, Func<INamedTypeSymbol, bool> predicate) {
    for (var container = type.ContainingType; container is not null; container = container.ContainingType)
      if (predicate(container)) {
        return true;
      }

    return false;
  }

  private static bool DerivesFrom(INamedTypeSymbol? type, INamedTypeSymbol? ancestor) {
    for (var current = type; current is not null; current = current.BaseType)
      if (IsSame(current, ancestor)) {
        return true;
      }

    return false;
  }

  private static bool IsSame(INamedTypeSymbol type, INamedTypeSymbol? other)
    => SymbolEqualityComparer.Default.Equals(type.OriginalDefinition, other?.OriginalDefinition);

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

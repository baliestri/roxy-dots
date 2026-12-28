// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Roxy.Entities.CodeAnalysis.Models;

namespace Roxy.Entities.CodeAnalysis.Classification;

/// <summary>
///   Judges what a system marked with <c>[Parallel]</c> declares. Its chunks run on several threads at once, so
///   everything <c>Execute</c> receives besides its own row is shared: the declaration can show that something
///   is shared, never that sharing it is safe.
/// </summary>
internal static class ParallelClassifier {
  internal static bool IsMarked(INamedTypeSymbol type)
    => KnownTypes.HasAttribute(type, KnownTypes.PARALLEL_ATTRIBUTE);

  /// <summary>
  ///   What a parameter of <c>Execute</c> would make every thread write to: a resource by reference, or a component
  ///   or a buffer of any entity through a lookup. Null when the parameter is fine. A command buffer is fine, because
  ///   each thread records into one of its own.
  /// </summary>
  internal static string? Rejects(ParameterKind kind)
    => kind switch {
      ParameterKind.WriteResource => DiagnosticIds.PARALLEL_WRITES_RESOURCE,
      // Unlike the row of a column, the target of a lookup may be the same entity on every thread.
      ParameterKind.WriteLookup or ParameterKind.WriteBufferLookup => DiagnosticIds.PARALLEL_WRITES_LOOKUP,
      var _ => null
    };

  /// <summary>
  ///   The state of the system that holds a reference. The system value is copied once per run, so every thread
  ///   reaches the same object through it. Values without references are plain copies and are not reported.
  /// </summary>
  internal static ImmutableArray<Violation> SharedReferences(INamedTypeSymbol type) {
    var shared = ImmutableArray.CreateBuilder<Violation>();
    foreach (var member in type.GetMembers()) {
      if (member is not IFieldSymbol { IsStatic: false, IsConst: false } field ||
          field.Type.IsUnmanagedType ||
          field.Type.TypeKind == TypeKind.Error) {
        continue;
      }

      // A backing field is reported where the programmer wrote it: on the property, or on the parameter of the
      // primary constructor it captures.
      var declared = field.AssociatedSymbol ?? (ISymbol?)CapturedParameter(type, field) ?? field;
      if (declared.Locations.Length != 0) {
        shared.Add(new Violation(DiagnosticIds.PARALLEL_SHARES_REFERENCE, declared.Locations[0], declared.Name));
      }
    }

    return shared.ToImmutable();
  }

  /// <summary>The mark on a type that is not a system, where nothing reads it.</summary>
  internal static ImmutableArray<Violation> OutsideSystem(INamedTypeSymbol type,
    CancellationToken cancellationToken) {
    foreach (var attribute in type.GetAttributes())
      if (KnownTypes.Is(attribute.AttributeClass, KnownTypes.PARALLEL_ATTRIBUTE) &&
          attribute.ApplicationSyntaxReference is { } reference) {
        return ImmutableArray.Create(new Violation(DiagnosticIds.PARALLEL_WITHOUT_EFFECT,
          reference.GetSyntax(cancellationToken).GetLocation(), type.Name));
      }

    return ImmutableArray<Violation>.Empty;
  }

  // The compiler names the field of a captured parameter after it, in a form no source name can take.
  private static IParameterSymbol? CapturedParameter(INamedTypeSymbol type, IFieldSymbol field) {
    if (!field.IsImplicitlyDeclared) {
      return null;
    }

    foreach (var constructor in type.InstanceConstructors)
      foreach (var parameter in constructor.Parameters)
        if (field.Name.Contains("<" + parameter.Name + ">")) {
          return parameter;
        }

    return null;
  }
}

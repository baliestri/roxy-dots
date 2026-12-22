// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Microsoft.CodeAnalysis;

namespace Roxy.Entities.CodeAnalysis.Classification;

/// <summary>
///   Tells whether a field that holds an entity shares bytes with another field of an explicit layout. What those
///   bytes mean then depends on the value, so nothing may be assumed about them.
/// </summary>
internal static class FieldOverlap {
  private const int ENTITY_BYTES = 16;
  private const int EXPLICIT_LAYOUT = 2;
  private const string STRUCT_LAYOUT_ATTRIBUTE = "System.Runtime.InteropServices.StructLayoutAttribute";
  private const string FIELD_OFFSET_ATTRIBUTE = "System.Runtime.InteropServices.FieldOffsetAttribute";

  /// <summary>
  ///   True unless the fields are known to be apart: a field whose size is uncertain is taken to reach the next one.
  ///   Layout attributes are only visible on source declarations, so a referenced struct is never reported.
  /// </summary>
  internal static bool MayOverlap(INamedTypeSymbol owner, IFieldSymbol field) {
    if (!HasExplicitLayout(owner)) {
      return false;
    }

    var start = OffsetOf(field);
    foreach (var member in owner.GetMembers()) {
      if (member is not IFieldSymbol { IsStatic: false } other ||
          SymbolEqualityComparer.Default.Equals(other, field)) {
        continue;
      }

      var otherStart = OffsetOf(other);
      var (first, distance) = otherStart < start ? (other, start - otherStart) : (field, otherStart - start);
      if (KnownSize(first) is not { } size ||
          size > distance) {
        return true;
      }
    }

    return false;
  }

  private static long? KnownSize(IFieldSymbol field) {
    if (KnownTypes.Is(field.Type, KnownTypes.ENTITY)) {
      return ENTITY_BYTES;
    }

    // For these the lower bound is exact: a primitive, an enum, or a buffer of primitives.
    var isExact = field.IsFixedSizeBuffer ||
                  field.Type.SpecialType != SpecialType.None ||
                  field.Type.TypeKind == TypeKind.Enum;
    var size = isExact ? MinimumSize.Of(field) : 0;
    return size == 0 ? null : size;
  }

  private static bool HasExplicitLayout(INamedTypeSymbol type) {
    foreach (var attribute in type.GetAttributes())
      if (KnownTypes.Is(attribute.AttributeClass, STRUCT_LAYOUT_ATTRIBUTE) &&
          attribute.ConstructorArguments is [{ Value: EXPLICIT_LAYOUT or (short)EXPLICIT_LAYOUT }]) {
        return true;
      }

    return false;
  }

  private static int OffsetOf(IFieldSymbol field) {
    foreach (var attribute in field.GetAttributes())
      if (KnownTypes.Is(attribute.AttributeClass, FIELD_OFFSET_ATTRIBUTE) &&
          attribute.ConstructorArguments is [{ Value: int offset }]) {
        return offset;
      }

    return 0;
  }
}

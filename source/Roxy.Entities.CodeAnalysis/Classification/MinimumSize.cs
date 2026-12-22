// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Microsoft.CodeAnalysis;

namespace Roxy.Entities.CodeAnalysis.Classification;

/// <summary>
///   Computes a lower bound, in bytes, for the size of a type. Padding is ignored and anything whose size is
///   not known for certain counts as zero, so the result may undercount but never overcounts.
/// </summary>
internal static class MinimumSize {
  private const int MAX_DEPTH = 32;
  private const long CEILING = long.MaxValue / 2;
  private const int EXPLICIT_LAYOUT = 2;
  private const string STRUCT_LAYOUT_ATTRIBUTE = "System.Runtime.InteropServices.StructLayoutAttribute";
  private const string FIELD_OFFSET_ATTRIBUTE = "System.Runtime.InteropServices.FieldOffsetAttribute";

  internal static long Of(ITypeSymbol type)
    => Of(type, 0);

  internal static long Of(IFieldSymbol field)
    => OfField(field, 0);

  private static long Of(ITypeSymbol type, int depth) {
    var primitive = OfPrimitive(type.SpecialType);
    if (primitive != 0 ||
        depth > MAX_DEPTH) {
      return primitive;
    }

    return type switch {
      INamedTypeSymbol { TypeKind: TypeKind.Enum, EnumUnderlyingType: { } underlying }
        => OfPrimitive(underlying.SpecialType),
      INamedTypeSymbol { TypeKind: TypeKind.Struct } named => OfStruct(named, depth),
      var _ => 0
    };
  }

  private static long OfPrimitive(SpecialType type)
    => type switch {
      SpecialType.System_Boolean or SpecialType.System_SByte or SpecialType.System_Byte => 1,
      SpecialType.System_Char or SpecialType.System_Int16 or SpecialType.System_UInt16 => 2,
      SpecialType.System_Int32 or SpecialType.System_UInt32 or SpecialType.System_Single => 4,
      SpecialType.System_Int64 or SpecialType.System_UInt64 or SpecialType.System_Double => 8,
      SpecialType.System_Decimal => 16,
      var _ => 0
    };

  private static long OfStruct(INamedTypeSymbol type, int depth) {
    // Layout attributes are only visible on source declarations. A referenced struct may overlap its fields,
    // so only its largest field is certain to fit inside it.
    var isSource = type.DeclaringSyntaxReferences.Length != 0;
    var isExplicit = isSource && HasExplicitLayout(type);
    long size = 0;
    foreach (var member in type.GetMembers()) {
      if (member is not IFieldSymbol { IsStatic: false } field) {
        continue;
      }

      var fieldSize = OfField(field, depth);
      size = isSource && !isExplicit
        ? Add(size, fieldSize)
        : Math.Max(size, Add(isExplicit ? OffsetOf(field) : 0, fieldSize));
    }

    return size;
  }

  private static long OfField(IFieldSymbol field, int depth) {
    if (!field.IsFixedSizeBuffer) {
      return Of(field.Type, depth + 1);
    }

    return field.Type is IPointerTypeSymbol pointer
      ? Multiply(OfPrimitive(pointer.PointedAtType.SpecialType), field.FixedSize)
      : 0;
  }

  private static bool HasExplicitLayout(INamedTypeSymbol type) {
    foreach (var attribute in type.GetAttributes())
      if (KnownTypes.Is(attribute.AttributeClass, STRUCT_LAYOUT_ATTRIBUTE) &&
          attribute.ConstructorArguments is [{ Value: EXPLICIT_LAYOUT or (short)EXPLICIT_LAYOUT }]) {
        return true;
      }

    return false;
  }

  private static long OffsetOf(IFieldSymbol field) {
    foreach (var attribute in field.GetAttributes())
      if (KnownTypes.Is(attribute.AttributeClass, FIELD_OFFSET_ATTRIBUTE) &&
          attribute.ConstructorArguments is [{ Value: int offset and > 0 }]) {
        return offset;
      }

    return 0;
  }

  private static long Add(long left, long right)
    => left > CEILING - right ? CEILING : left + right;

  private static long Multiply(long size, int count)
    => count <= 0 ? 0 : Math.Min(CEILING, size * count);
}

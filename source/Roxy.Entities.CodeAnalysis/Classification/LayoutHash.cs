// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Globalization;
using System.Text;
using Microsoft.CodeAnalysis;

namespace Roxy.Entities.CodeAnalysis.Classification;

/// <summary>
///   Computes a 64-bit hash of what a type's bytes mean: the name, type and order of each instance field, nested
///   structs included, and the layout attributes that move them. Snapshots compare it to catch a component whose
///   fields changed while its size stayed the same. The hash is never zero, which means "unknown" at run time.
/// </summary>
internal static class LayoutHash {
  private const int MAX_DEPTH = 32;
  private const ulong FNV_OFFSET = 14_695_981_039_346_656_037;
  private const ulong FNV_PRIME = 1_099_511_628_211;
  private const string STRUCT_LAYOUT_ATTRIBUTE = "System.Runtime.InteropServices.StructLayoutAttribute";
  private const string FIELD_OFFSET_ATTRIBUTE = "System.Runtime.InteropServices.FieldOffsetAttribute";

  internal static ulong Of(ITypeSymbol type) {
    var text = new StringBuilder();
    Describe(type, text, 0);
    var hash = FNV_OFFSET;
    foreach (var value in Encoding.UTF8.GetBytes(text.ToString())) {
      hash ^= value;
      hash *= FNV_PRIME;
    }

    return hash == 0 ? 1 : hash;
  }

  /// <summary>The text the hash is taken from; exposed so tests can say what it covers.</summary>
  internal static string Describe(ITypeSymbol type) {
    var text = new StringBuilder();
    Describe(type, text, 0);
    return text.ToString();
  }

  private static void Describe(ITypeSymbol type, StringBuilder text, int depth) {
    if (Keyword(type.SpecialType) is { } keyword) {
      text.Append(keyword);
      return;
    }

    switch (type) {
      // An enum is stored as its underlying type; renaming it or its members moves no byte.
      case INamedTypeSymbol { TypeKind: TypeKind.Enum, EnumUnderlyingType: { } underlying }:
        Describe(underlying, text, depth);
        return;
      case IPointerTypeSymbol or IFunctionPointerTypeSymbol:
        text.Append('*');
        return;
      // A nested struct is described by its fields, not its name, so moving or renaming it keeps the hash.
      case INamedTypeSymbol { TypeKind: TypeKind.Struct } named when depth < MAX_DEPTH:
        DescribeStruct(named, text, depth);
        return;
      default:
        text.Append(type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat));
        return;
    }
  }

  private static void DescribeStruct(INamedTypeSymbol type, StringBuilder text, int depth) {
    AppendStructLayout(type, text);
    text.Append('{');
    foreach (var member in type.GetMembers()) {
      if (member is not IFieldSymbol { IsStatic: false } field) {
        continue;
      }

      // An auto-property is named after the property, not its backing field.
      text.Append(field.AssociatedSymbol?.Name ?? field.Name).Append(':');
      if (field is { IsFixedSizeBuffer: true, Type: IPointerTypeSymbol pointer }) {
        Describe(pointer.PointedAtType, text, depth + 1);
        text.Append('[').Append(field.FixedSize.ToString(CultureInfo.InvariantCulture)).Append(']');
      }
      else {
        Describe(field.Type, text, depth + 1);
      }

      AppendFieldOffset(field, text);
      text.Append(';');
    }

    text.Append('}');
  }

  private static void AppendStructLayout(INamedTypeSymbol type, StringBuilder text) {
    foreach (var attribute in type.GetAttributes()) {
      if (!KnownTypes.Is(attribute.AttributeClass, STRUCT_LAYOUT_ATTRIBUTE)) {
        continue;
      }

      text.Append("layout(");
      if (attribute.ConstructorArguments is [{ Value: { } kind }]) {
        text.Append(Convert.ToInt32(kind, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture));
      }

      foreach (var argument in attribute.NamedArguments)
        if (argument.Key is "Pack" or "Size") {
          text.Append(',').Append(argument.Key).Append('=')
            .Append(Convert.ToString(argument.Value.Value, CultureInfo.InvariantCulture));
        }

      text.Append(')');
    }
  }

  private static void AppendFieldOffset(IFieldSymbol field, StringBuilder text) {
    foreach (var attribute in field.GetAttributes())
      if (KnownTypes.Is(attribute.AttributeClass, FIELD_OFFSET_ATTRIBUTE) &&
          attribute.ConstructorArguments is [{ Value: int offset }]) {
        text.Append('@').Append(offset.ToString(CultureInfo.InvariantCulture));
      }
  }

  private static string? Keyword(SpecialType type)
    => type switch {
      SpecialType.System_Boolean => "bool",
      SpecialType.System_Char => "char",
      SpecialType.System_SByte => "sbyte",
      SpecialType.System_Byte => "byte",
      SpecialType.System_Int16 => "short",
      SpecialType.System_UInt16 => "ushort",
      SpecialType.System_Int32 => "int",
      SpecialType.System_UInt32 => "uint",
      SpecialType.System_Int64 => "long",
      SpecialType.System_UInt64 => "ulong",
      SpecialType.System_IntPtr => "nint",
      SpecialType.System_UIntPtr => "nuint",
      SpecialType.System_Single => "float",
      SpecialType.System_Double => "double",
      SpecialType.System_Decimal => "decimal",
      var _ => null
    };
}

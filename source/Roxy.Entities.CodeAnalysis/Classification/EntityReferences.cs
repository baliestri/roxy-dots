// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Collections.Immutable;
using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Roxy.Entities.CodeAnalysis.Models;

namespace Roxy.Entities.CodeAnalysis.Classification;

/// <summary>
///   Finds every entity handle stored inside a type and writes the code that maps it when a snapshot is restored.
///   Each step yields an expression that refers to the field in place, so nested values are never copied back.
/// </summary>
internal sealed class EntityReferences {
  private const int MAX_DEPTH = 32;
  private const string INLINE_ARRAY_ATTRIBUTE = "System.Runtime.CompilerServices.InlineArrayAttribute";
  private const string UNSAFE = "global::System.Runtime.CompilerServices.Unsafe";
  private const string ACCESSOR = "global::System.Runtime.CompilerServices.UnsafeAccessor";

  private readonly ImmutableArray<string>.Builder _accessors = ImmutableArray.CreateBuilder<string>();
  private readonly IAssemblySymbol _assembly;
  private readonly ImmutableArray<string>.Builder _statements = ImmutableArray.CreateBuilder<string>();
  private int _locals;
  private string? _unreachable;

  private EntityReferences(IAssemblySymbol assembly)
    => _assembly = assembly;

  /// <summary>Describes the mapper of <paramref name="type" />, generated into <paramref name="assembly" />.</summary>
  /// <param name="type">A component or a resource.</param>
  /// <param name="assembly">The assembly of the module, which decides what generated code can name.</param>
  /// <param name="unreachable">The first field that holds a handle generated code cannot map, or null.</param>
  internal static ReferenceModel Of(ITypeSymbol type, IAssemblySymbol assembly, out string? unreachable) {
    unreachable = null;
    if (!Holds(type, 0)) {
      return ReferenceModel.None;
    }

    var references = new EntityReferences(assembly);
    references.Visit(type, "value", type.Name, 0);
    unreachable = references._unreachable;
    return references._statements.Count == 0
      ? ReferenceModel.None
      : new ReferenceModel(new EquatableArray<string>(references._accessors.ToImmutable()),
        new EquatableArray<string>(references._statements.ToImmutable()));
  }

  private static bool Holds(ITypeSymbol type, int depth) {
    if (KnownTypes.Is(type, KnownTypes.ENTITY)) {
      return true;
    }

    // Primitive types are structs whose only field has their own type.
    if (type is not INamedTypeSymbol { TypeKind: TypeKind.Struct, SpecialType: SpecialType.None } ||
        depth >= MAX_DEPTH) {
      return false;
    }

    foreach (var member in type.GetMembers())
      if (member is IFieldSymbol { IsStatic: false, IsFixedSizeBuffer: false } field &&
          Holds(field.Type, depth + 1)) {
        return true;
      }

    return false;
  }

  private void Visit(ITypeSymbol type, string expression, string path, int depth) {
    if (KnownTypes.Is(type, KnownTypes.ENTITY)) {
      _statements.Add(expression + " = map.Map(" + expression + ");");
      return;
    }

    var named = (INamedTypeSymbol)type;
    if (named.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T) {
      // When there is no value this refers to a default one, which no handle in use matches.
      Visit(named.TypeArguments[0],
        UNSAFE + ".AsRef(in global::System.Nullable.GetValueRefOrDefaultRef(in " + expression + "))", path, depth + 1);
      return;
    }

    if (KnownTypes.HasAttribute(named, INLINE_ARRAY_ATTRIBUTE)) {
      VisitInlineArray(named, expression, path, depth);
      return;
    }

    foreach (var member in named.GetMembers())
      if (member is IFieldSymbol { IsStatic: false, IsFixedSizeBuffer: false } field &&
          Holds(field.Type, depth + 1)) {
        VisitField(named, field, expression, path, depth);
      }
  }

  private void VisitInlineArray(INamedTypeSymbol type, string expression, string path, int depth) {
    foreach (var member in type.GetMembers()) {
      if (member is not IFieldSymbol { IsStatic: false } field) {
        continue;
      }

      var item = NextLocal();
      _statements.Add("foreach (ref var " + item + " in " + expression + ")");
      _statements.Add("{");
      Visit(field.Type, item, path, depth + 1);
      _statements.Add("}");
    }
  }

  private void VisitField(INamedTypeSymbol owner, IFieldSymbol field, string expression, string path, int depth) {
    var property = BackedProperty(owner, field);
    var fieldPath = path + "." + (property?.Name ?? field.Name);
    if (FieldOverlap.MayOverlap(owner, field)) {
      _unreachable ??= fieldPath;
      return;
    }

    if (property is null &&
        IsAccessible(field.DeclaredAccessibility, owner)) {
      var access = expression + "." + Identifier(field.Name);
      Visit(field.Type, field.IsReadOnly ? UNSAFE + ".AsRef(in " + access + ")" : access, fieldPath, depth + 1);
      return;
    }

    // No single accessor finds a field whose declared type is a type parameter on both .NET 8 and .NET 10.
    if (!DependsOnTypeParameter(field.OriginalDefinition.Type) &&
        CanName(owner) &&
        CanName(field.Type)) {
      Visit(field.Type, AddAccessor(owner, field) + "(ref " + expression + ")", fieldPath, depth + 1);
      return;
    }

    if (property is { GetMethod: { } getter, SetMethod: { } setter } &&
        IsAccessible(getter.DeclaredAccessibility, owner) &&
        IsAccessible(setter.DeclaredAccessibility, owner)) {
      var copy = NextLocal();
      var name = Identifier(property.Name);
      _statements.Add("var " + copy + " = " + expression + "." + name + ";");
      Visit(field.Type, copy, fieldPath, depth + 1);
      _statements.Add(expression + " = " + expression + " with { " + name + " = " + copy + " };");
      return;
    }

    _unreachable ??= fieldPath;
  }

  private string AddAccessor(INamedTypeSymbol owner, IFieldSymbol field) {
    var name = "Field" + _accessors.Count.ToString(CultureInfo.InvariantCulture);
    _accessors.Add("[" + ACCESSOR + "(" + ACCESSOR + "Kind.Field, Name = " +
                   SymbolDisplay.FormatLiteral(field.Name, true) + ")] private static extern ref " + Name(field.Type) +
                   " " + name + "(ref " + Name(owner) + " value);");
    return name;
  }

  private string NextLocal()
    => "item" + _locals++.ToString(CultureInfo.InvariantCulture);

  private static string Name(ITypeSymbol type)
    => type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);

  private static string Identifier(string name)
    => SyntaxFacts.GetKeywordKind(name) == SyntaxKind.None ? name : "@" + name;

  // The name works for referenced assemblies too, where a backing field is not linked to its property.
  private static IPropertySymbol? BackedProperty(INamedTypeSymbol owner, IFieldSymbol field) {
    const string SUFFIX = ">k__BackingField";
    if (field.Name.Length == 0 ||
        field.Name[0] != '<' ||
        !field.Name.EndsWith(SUFFIX, StringComparison.Ordinal)) {
      return null;
    }

    foreach (var member in owner.GetMembers(field.Name.Substring(1, field.Name.Length - SUFFIX.Length - 1)))
      if (member is IPropertySymbol property) {
        return property;
      }

    return null;
  }

  private static bool DependsOnTypeParameter(ITypeSymbol type) {
    if (type is ITypeParameterSymbol) {
      return true;
    }

    for (var current = type as INamedTypeSymbol; current is not null; current = current.ContainingType)
      foreach (var argument in current.TypeArguments)
        if (DependsOnTypeParameter(argument)) {
          return true;
        }

    return false;
  }

  private bool CanName(ITypeSymbol type) {
    for (var current = type as INamedTypeSymbol; current is not null; current = current.ContainingType) {
      if (current.IsFileLocal ||
          !IsAccessible(current.DeclaredAccessibility, current)) {
        return false;
      }

      foreach (var argument in current.TypeArguments)
        if (!CanName(argument)) {
          return false;
        }
    }

    return true;
  }

  private bool IsAccessible(Accessibility accessibility, INamedTypeSymbol owner)
    => accessibility == Accessibility.Public ||
       accessibility is Accessibility.Internal or Accessibility.ProtectedOrInternal &&
       SymbolEqualityComparer.Default.Equals(owner.ContainingAssembly, _assembly);
}

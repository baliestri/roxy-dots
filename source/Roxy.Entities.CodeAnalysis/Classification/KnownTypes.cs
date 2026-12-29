// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Roxy.Entities.CodeAnalysis.Classification;

/// <summary>Metadata names of the runtime contracts the generator and analyzers recognize.</summary>
internal static class KnownTypes {
  internal const string COMPONENT_ATTRIBUTE = "Roxy.Entities.ComponentAttribute";
  internal const string TAG_ATTRIBUTE = "Roxy.Entities.TagAttribute";
  internal const string BUFFER_ELEMENT_ATTRIBUTE = "Roxy.Entities.BufferElementAttribute";
  internal const string MODULE_ATTRIBUTE = "Roxy.Entities.ModuleAttribute";
  internal const string REGISTERS_ATTRIBUTE = "Roxy.Entities.RegistersAttribute`1";
  internal const string REGISTERS_RESOURCE_ATTRIBUTE = "Roxy.Entities.RegistersResourceAttribute`1";
  internal const string FORMER_NAME_ATTRIBUTE = "Roxy.Entities.FormerNameAttribute";
  internal const string DROPS_COMPONENT_ATTRIBUTE = "Roxy.Entities.DropsComponentAttribute";
  internal const string DROPS_RESOURCE_ATTRIBUTE = "Roxy.Entities.DropsResourceAttribute";
  internal const string SYSTEM_ATTRIBUTE = "Roxy.Entities.SystemAttribute";
  internal const string INPUT_ATTRIBUTE = "Roxy.Entities.InputAttribute";
  internal const string RESOURCE_ATTRIBUTE = "Roxy.Entities.ResourceAttribute";
  internal const string WITH_ALL_ATTRIBUTE = "Roxy.Entities.WithAllAttribute`1";
  internal const string WITH_ANY_ATTRIBUTE = "Roxy.Entities.WithAnyAttribute`1";
  internal const string WITH_NONE_ATTRIBUTE = "Roxy.Entities.WithNoneAttribute`1";
  internal const string WITH_CHANGED_ATTRIBUTE = "Roxy.Entities.WithChangedAttribute`1";
  internal const string RUN_BEFORE_ATTRIBUTE = "Roxy.Entities.RunBeforeAttribute`1";
  internal const string RUN_AFTER_ATTRIBUTE = "Roxy.Entities.RunAfterAttribute`1";
  internal const string PARALLEL_ATTRIBUTE = "Roxy.Entities.ParallelAttribute";
  internal const string COMPONENT_INTERFACE = "Roxy.Entities.IComponent";
  internal const string BUFFER_ELEMENT_INTERFACE = "Roxy.Entities.IBufferElement";
  internal const string ENABLEABLE_INTERFACE = "Roxy.Entities.IEnableableComponent";
  internal const string CLEANUP_INTERFACE = "Roxy.Entities.ICleanupComponent";
  internal const string MIGRATES_TO_INTERFACE = "Roxy.Entities.Serialization.IMigratesTo`1";
  internal const string RUNTIME_BUILDER = "Roxy.Entities.RuntimeBuilder";
  internal const string SYSTEM_INTERFACE = "Roxy.Entities.ISystem";
  internal const string OPTIONAL_READ = "Roxy.Entities.OptionalRead`1";
  internal const string OPTIONAL_WRITE = "Roxy.Entities.OptionalWrite`1";
  internal const string READ_LOOKUP = "Roxy.Entities.ReadLookup`1";
  internal const string WRITE_LOOKUP = "Roxy.Entities.WriteLookup`1";
  internal const string READ_BUFFER = "Roxy.Entities.ReadBuffer`1";
  internal const string WRITE_BUFFER = "Roxy.Entities.WriteBuffer`1";
  internal const string READ_BUFFER_LOOKUP = "Roxy.Entities.ReadBufferLookup`1";
  internal const string WRITE_BUFFER_LOOKUP = "Roxy.Entities.WriteBufferLookup`1";
  internal const string ENTITY = "Roxy.Entities.Entity";
  internal const string WORLD = "Roxy.Entities.World";
  internal const string COMMAND_BUFFER = "Roxy.Entities.CommandBuffer";
  internal const string ENTITY_BLUEPRINT = "Roxy.Entities.EntityBlueprint";

  private readonly static SymbolDisplayFormat _metadataFormat = new(
    typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypesAndNamespaces);

  /// <summary>Compares a type with a metadata name such as <c>Namespace.Type`1</c>, ignoring type arguments.</summary>
  internal static bool Is(ITypeSymbol? type, string metadataName) {
    if (type is not INamedTypeSymbol named) {
      return false;
    }

    var definition = named.OriginalDefinition;
    var name = definition.ToDisplayString(_metadataFormat);
    if (definition.Arity != 0) {
      name += "`" + definition.Arity.ToString(CultureInfo.InvariantCulture);
    }

    return string.Equals(name, metadataName, StringComparison.Ordinal);
  }

  internal static bool HasAttribute(ISymbol symbol, string metadataName) {
    foreach (var attribute in symbol.GetAttributes())
      if (Is(attribute.AttributeClass, metadataName)) {
        return true;
      }

    return false;
  }

  /// <summary>True when any source declaration of the type carries the <c>partial</c> modifier.</summary>
  internal static bool IsPartial(INamedTypeSymbol type, CancellationToken cancellationToken) {
    foreach (var reference in type.DeclaringSyntaxReferences)
      if (reference.GetSyntax(cancellationToken) is TypeDeclarationSyntax declaration &&
          declaration.Modifiers.Any(SyntaxKind.PartialKeyword)) {
        return true;
      }

    return false;
  }

  /// <summary>The keywords that declare the type, which every partial declaration of it has to repeat.</summary>
  internal static string KeywordOf(INamedTypeSymbol type)
    => type switch {
      { IsRecord: true, TypeKind: TypeKind.Struct } => "record struct",
      { IsRecord: true } => "record",
      { TypeKind: TypeKind.Struct } => "struct",
      { TypeKind: TypeKind.Interface } => "interface",
      var _ => "class"
    };

  internal static bool Implements(ITypeSymbol type, string metadataName) {
    foreach (var candidate in type.AllInterfaces)
      if (Is(candidate, metadataName)) {
        return true;
      }

    return false;
  }
}

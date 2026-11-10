// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under zlib license.
// See the LICENSE file in the repository root for full license text.

using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Roxy.Entities.CodeAnalysis.Classification;

namespace Roxy.Entities.CodeAnalysis.Diagnostics;

/// <summary>The public diagnostic catalog. Every rule is an error: it marks a declaration that cannot be generated.</summary>
internal static class Descriptors {
  private const string CATEGORY = "Roxy.Entities";

  private readonly static ImmutableDictionary<string, DiagnosticDescriptor> ById = Create();

  internal static ImmutableArray<DiagnosticDescriptor> All { get; } = ById.Values
    .OrderBy(static descriptor => descriptor.Id, StringComparer.Ordinal).ToImmutableArray();

  internal static DiagnosticDescriptor Get(string id)
    => ById[id];

  private static ImmutableDictionary<string, DiagnosticDescriptor> Create() {
    var builder = ImmutableDictionary.CreateBuilder<string, DiagnosticDescriptor>(StringComparer.Ordinal);
    Add(builder, DiagnosticIds.MISSING_COMPONENT_INTERFACE, "Component does not implement IComponent",
      "'{0}' is marked as a component or tag but does not implement IComponent");
    Add(builder, DiagnosticIds.MISSING_MARKER, "IComponent without a component or tag marker",
      "'{0}' implements IComponent but is not marked with [Component] or [Tag]");
    Add(builder, DiagnosticIds.CONTRADICTORY_MARKERS, "Component and tag markers on the same type",
      "'{0}' is marked with both [Component] and [Tag]; use exactly one");
    Add(builder, DiagnosticIds.MANAGED_COMPONENT, "Component is not unmanaged",
      "Component '{0}' must be an unmanaged struct; it contains a managed reference");
    Add(builder, DiagnosticIds.TAG_WITH_FIELDS, "Tag declares instance fields",
      "Tag '{0}' must not declare instance fields, including auto-property backing fields");
    Add(builder, DiagnosticIds.INACCESSIBLE_COMPONENT, "Component is not accessible to the module",
      "'{0}' cannot be registered by the assembly module because it is not accessible; make it at least internal",
      true);
    Add(builder, DiagnosticIds.INVALID_MODULE_SHAPE, "Module has an unsupported shape",
      "Module '{0}' must be a non-generic, top-level partial struct");
    Add(builder, DiagnosticIds.MULTIPLE_MODULES, "More than one module in the assembly",
      "'{0}' is an additional [Module]; an assembly declares at most one module", true);
    Add(builder, DiagnosticIds.REGISTERS_WITHOUT_MODULE, "Registers attribute outside a module",
      "'{0}' uses [Registers<T>] but is not marked with [Module]");
    return builder.ToImmutable();
  }

  private static void Add(ImmutableDictionary<string, DiagnosticDescriptor>.Builder builder, string id, string title,
    string message, bool compilationEnd = false)
    => builder.Add(id, new DiagnosticDescriptor(id, title, message, CATEGORY, DiagnosticSeverity.Error, true,
      customTags: compilationEnd ? [WellKnownDiagnosticTags.CompilationEnd] : []));
}

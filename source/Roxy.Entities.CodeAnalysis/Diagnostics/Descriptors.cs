// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Roxy.Entities.CodeAnalysis.Classification;

namespace Roxy.Entities.CodeAnalysis.Diagnostics;

/// <summary>
///   The public diagnostic catalog. An error marks a declaration that cannot be generated or can never work; a
///   warning or suggestion marks a concrete cost in a declaration that is still generated.
/// </summary>
internal static class Descriptors {
  private const string CATEGORY = "Roxy.Entities";

  /// <summary>Every rule has a page named after its identifier in <c>wiki/diagnostics</c>.</summary>
  private const string HELP_LINK_BASE = "https://github.com/baliestri/roxy-dots/blob/main/wiki/diagnostics/";

  private readonly static ImmutableDictionary<string, DiagnosticDescriptor> _byId = Create();

  internal static ImmutableArray<DiagnosticDescriptor> All { get; } = _byId.Values
    .OrderBy(static descriptor => descriptor.Id, StringComparer.Ordinal).ToImmutableArray();

  internal static DiagnosticDescriptor Get(string id)
    => _byId[id];

  private static ImmutableDictionary<string, DiagnosticDescriptor> Create() {
    var builder = ImmutableDictionary.CreateBuilder<string, DiagnosticDescriptor>(StringComparer.Ordinal);
    AddComponentRules(builder);
    Add(builder, DiagnosticIds.INVALID_SYSTEM_SHAPE, "System has an unsupported shape",
      "System '{0}' must be a non-generic readonly partial struct that implements ISystem, and every containing type must be partial and non-generic; neither the system nor a containing type can be file-local");
    Add(builder, DiagnosticIds.EXECUTE_COUNT, "System must declare exactly one Execute method",
      "System '{0}' must declare exactly one method named Execute");
    Add(builder, DiagnosticIds.INVALID_EXECUTE_SHAPE, "Execute has an unsupported shape",
      "'{0}' must be a synchronous, non-generic instance method that returns void");
    Add(builder, DiagnosticIds.COMPONENT_BY_VALUE, "Component passed by value",
      "Component parameter '{0}' must be passed by ref (read and write) or in (read only)");
    Add(builder, DiagnosticIds.DUPLICATE_COMPONENT, "Component used by more than one parameter",
      "Parameter '{0}' repeats a component that another column, optional parameter, or buffer, or another lookup of the same kind, of this system already uses");
    Add(builder, DiagnosticIds.TAG_AS_DATA, "Tag used as a data parameter",
      "Parameter '{0}' is a tag, which has no data; use it in a filter or through a ReadLookup");
    Add(builder, DiagnosticIds.EXCLUDED_COMPONENT, "Component is excluded by a filter",
      "Parameter '{0}' is a component that the system also excludes with [WithNone]");
    Add(builder, DiagnosticIds.INVALID_INPUT, "Input parameter is not supported",
      "Input parameter '{0}' must be passed by in and have an unmanaged type that is at least as accessible as the system, including the types that contain it and its type arguments");
    Add(builder, DiagnosticIds.UNSUPPORTED_PARAMETER, "Parameter is not supported by Execute",
      "Parameter '{0}' is not supported; use a component by ref or in, an OptionalRead, OptionalWrite, ReadLookup, or WriteLookup of a component, a ReadBuffer, WriteBuffer, ReadBufferLookup, or WriteBufferLookup of a buffer element, a single Entity, an [Input] value, a [Resource], or a CommandBuffer");
    Add(builder, DiagnosticIds.STRUCTURAL_CALL, "Structural change inside Execute",
      "'{0}' needs exclusive access and fails while a runner holds access to the same World; do it after the run, recording entity changes in a CommandBuffer",
      DiagnosticSeverity.Warning);
    Add(builder, DiagnosticIds.LARGE_INPUT, "Input is large",
      "Input parameter '{0}' is larger than 1,024 bytes and is copied on every run", DiagnosticSeverity.Warning);
    Add(builder, DiagnosticIds.REDUNDANT_FILTER, "Filter repeats a column",
      "[WithAll<{0}>] is redundant because '{0}' is already a column of Execute", DiagnosticSeverity.Info);
    Add(builder, DiagnosticIds.INVALID_RESOURCE, "Resource parameter is not supported",
      "Resource parameter '{0}' must be passed by in or ref, have an unmanaged type, and not be an [Input]");
    Add(builder, DiagnosticIds.DUPLICATE_RESOURCE, "Resource used by more than one parameter",
      "Parameter '{0}' repeats a resource type that another parameter of this system already uses");
    Add(builder, DiagnosticIds.INVALID_COMMANDS, "Command buffer parameter is not supported",
      "Command buffer parameter '{0}' must be passed by value, and Execute takes at most one");
    Add(builder, DiagnosticIds.INVALID_OPTIONAL, "Optional component, buffer, or lookup is not passed by value",
      "Parameter '{0}' must be passed by value; optional components, buffers, and lookups are references already");
    Add(builder, DiagnosticIds.BUFFER_AS_COMPONENT, "Buffer element used as a component",
      "Parameter '{0}' takes a buffer element as if the entity had one value of it; take the buffer with ReadBuffer or WriteBuffer, or the buffers of any entity with ReadBufferLookup or WriteBufferLookup");
    AddAttributeRules(builder);
    AddLookupRules(builder);
    AddOrderRules(builder);
    AddParallelRules(builder);
    AddModuleRules(builder);
    return builder.ToImmutable();
  }

  private static void AddComponentRules(ImmutableDictionary<string, DiagnosticDescriptor>.Builder builder) {
    Add(builder, DiagnosticIds.MISSING_COMPONENT_INTERFACE, "Component does not implement its interface",
      "'{0}' does not implement the interface of its marker: IComponent for [Component] and [Tag], or IBufferElement for [BufferElement]");
    Add(builder, DiagnosticIds.MISSING_MARKER, "Component without a marker",
      "'{0}' is not marked: a type that implements IComponent needs [Component] or [Tag], and one that implements IBufferElement needs [BufferElement]");
    Add(builder, DiagnosticIds.CONTRADICTORY_MARKERS, "Component with more than one marker",
      "'{0}' is marked with more than one of [Component], [Tag], and [BufferElement]; use exactly one");
    Add(builder, DiagnosticIds.MANAGED_COMPONENT, "Component is not unmanaged",
      "Component '{0}' must be an unmanaged struct; it contains a managed reference");
    Add(builder, DiagnosticIds.TAG_WITH_FIELDS, "Tag declares instance fields",
      "Tag '{0}' must not declare instance fields, including auto-property backing fields");
    Add(builder, DiagnosticIds.INACCESSIBLE_COMPONENT, "Component is not accessible to the module",
      "'{0}' cannot be registered by the assembly module because generated code cannot name it; make it, the types that contain it, and its type arguments at least internal and not file-local",
      compilationEnd: true);
    Add(builder, DiagnosticIds.OVERSIZED_COMPONENT, "Component does not fit in a chunk",
      "Component '{0}' is larger than 16,368 bytes, or is a buffer whose header and inline elements are larger than 16,320 bytes, so not even one entity with it fits in a chunk");
    Add(builder, DiagnosticIds.UNMAPPED_REFERENCE, "Entity reference is not mapped",
      "'{0}' holds an Entity that generated code cannot reach, so it still names the source World after a snapshot is restored, and cannot hold a CommandBuffer.Reference; map it with RuntimeBuilder.MapEntityReferences",
      DiagnosticSeverity.Warning, true);
    Add(builder, DiagnosticIds.INVALID_BUFFER_ELEMENT, "Buffer element is not valid",
      "Buffer element '{0}' must be marked with [BufferElement], must not implement IEnableableComponent, and must not have a negative InlineCapacity");
    Add(builder, DiagnosticIds.ENABLEABLE_CLEANUP, "Cleanup component can be disabled",
      "Cleanup component '{0}' must not implement IEnableableComponent, because queries skip it while it is disabled and nothing would clean it up");
  }

  // What a type or a module says about the snapshots of older versions.
  private static void AddFormerNameRules(ImmutableDictionary<string, DiagnosticDescriptor>.Builder builder) {
    Add(builder, DiagnosticIds.UNUSABLE_FORMER_NAME, "Former name cannot be used",
      "The module cannot use the former name of {0}", compilationEnd: true);
    Add(builder, DiagnosticIds.MISSING_FORMER_NAME, "Old version has no former name",
      "'{0}' implements IMigratesTo<T> but does not say which name older snapshots gave it, so the module ignores it; add [FormerName]",
      DiagnosticSeverity.Warning, true);
  }

  private static void AddModuleRules(ImmutableDictionary<string, DiagnosticDescriptor>.Builder builder) {
    AddFormerNameRules(builder);
    Add(builder, DiagnosticIds.INVALID_MODULE_SHAPE, "Module has an unsupported shape",
      "Module '{0}' must be a non-generic, top-level partial struct that is not file-local");
    Add(builder, DiagnosticIds.MULTIPLE_MODULES, "More than one module in the assembly",
      "'{0}' is an additional [Module]; an assembly declares at most one module", compilationEnd: true);
    Add(builder, DiagnosticIds.REGISTERS_WITHOUT_MODULE, "Attribute is only valid on a module",
      "'{0}' uses [Registers<T>], [RegistersResource<T>], [DropsComponent] or [DropsResource] but is not marked with [Module]");
  }

  // What can be told about [RunBefore] and [RunAfter] from one system alone.
  private static void AddOrderRules(ImmutableDictionary<string, DiagnosticDescriptor>.Builder builder) {
    Add(builder, DiagnosticIds.SELF_ORDER, "System is ordered against itself",
      "System '{0}' declares that it runs before or after itself");
    Add(builder, DiagnosticIds.CONTRADICTORY_ORDER, "Order constraints contradict each other",
      "This system declares that it runs both before and after '{0}'");
    Add(builder, DiagnosticIds.DUPLICATE_ORDER, "Order constraint is repeated",
      "This system already declares the same order constraint on '{0}'", DiagnosticSeverity.Info);
    Add(builder, DiagnosticIds.ORDER_WITHOUT_EFFECT, "Order constraint has no effect",
      "This order constraint never has an effect: {0}", DiagnosticSeverity.Warning);
  }

  // What the attributes of a system must not name.
  private static void AddAttributeRules(ImmutableDictionary<string, DiagnosticDescriptor>.Builder builder) {
    Add(builder, DiagnosticIds.INVALID_CHANGE_FILTER, "Change filter is not supported",
      "[WithChanged<{0}>] cannot select anything: '{0}' is a tag that cannot be disabled, which has nothing to change, or the system also excludes it with [WithNone]");
    Add(builder, DiagnosticIds.FILE_LOCAL_ARGUMENT, "Attribute of a system names a file-local type",
      "The generated runner cannot name '{0}', because it is in another file and the type, or one it is built from, is file-local; remove the 'file' modifier");
  }

  // What a component reached through a lookup must not share with the rest of the system, or with other threads.
  private static void AddLookupRules(ImmutableDictionary<string, DiagnosticDescriptor>.Builder builder) {
    Add(builder, DiagnosticIds.CONFLICTING_LOOKUP, "Lookup conflicts with another use of its component",
      "Lookup '{0}' shares its component with another parameter or a [WithChanged] of this system, and one of them writes it, so the result would depend on the order of the rows; find the row's own Entity through a single WriteLookup or, in a parallel system or one with [WithChanged], split the system in two");
    Add(builder, DiagnosticIds.PARALLEL_WRITES_LOOKUP, "Parallel system writes through a lookup",
      "Lookup '{0}' writes components of any entity, but a parallel system runs on several threads at once and two of them could write the same one; use a ReadLookup, record the change in a CommandBuffer, or remove [Parallel]");
  }

  // What several threads running the same system at once must not share, and a mark that marks nothing.
  private static void AddParallelRules(ImmutableDictionary<string, DiagnosticDescriptor>.Builder builder) {
    Add(builder, DiagnosticIds.PARALLEL_WRITES_RESOURCE, "Parallel system writes a resource",
      "Resource parameter '{0}' is passed by ref, but a parallel system runs on several threads at once and can only read a resource; pass it by in or remove [Parallel]");
    Add(builder, DiagnosticIds.PARALLEL_SHARES_REFERENCE, "Parallel system shares a reference",
      "'{0}' holds a reference, so every thread of this parallel system shares what it refers to, and the runtime does not protect it",
      DiagnosticSeverity.Warning);
    Add(builder, DiagnosticIds.PARALLEL_WITHOUT_EFFECT, "Parallel has no effect",
      "[Parallel] has no effect: '{0}' is not marked with [System]", DiagnosticSeverity.Warning);
  }

  private static void Add(ImmutableDictionary<string, DiagnosticDescriptor>.Builder builder, string id, string title,
    string message, DiagnosticSeverity severity = DiagnosticSeverity.Error, bool compilationEnd = false)
    => builder.Add(id, new DiagnosticDescriptor(id, title, message, CATEGORY, severity, true,
      helpLinkUri: HELP_LINK_BASE + id + ".md",
      customTags: compilationEnd ? [WellKnownDiagnosticTags.CompilationEnd] : []));
}

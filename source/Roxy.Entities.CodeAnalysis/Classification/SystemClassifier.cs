// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Roxy.Entities.CodeAnalysis.Models;

namespace Roxy.Entities.CodeAnalysis.Classification;

/// <summary>Pure classification shared by the generator and the analyzers.</summary>
internal static class SystemClassifier {
  private const long LARGE_INPUT_BYTES = 1024;

  private readonly static SystemClassification _notASystem = new(null, ImmutableArray<Violation>.Empty,
    ImmutableArray<Violation>.Empty);

  internal static SystemClassification Classify(INamedTypeSymbol type, CancellationToken cancellationToken) {
    if (!KnownTypes.HasAttribute(type, KnownTypes.SYSTEM_ATTRIBUTE)) {
      // Attributes that only mean something on a system are pointed out where they mean nothing.
      var misplaced = OrderClassifier.OutsideSystem(type, cancellationToken)
        .AddRange(ParallelClassifier.OutsideSystem(type, cancellationToken));
      return misplaced.IsEmpty
        ? _notASystem
        : new SystemClassification(null, ImmutableArray<Violation>.Empty, misplaced);
    }

    if (!HasSystemShape(type, cancellationToken)) {
      return Invalid(DiagnosticIds.INVALID_SYSTEM_SHAPE, LocationOf(type), type.Name);
    }

    if (FindExecute(type) is not { } execute) {
      return Invalid(DiagnosticIds.EXECUTE_COUNT, LocationOf(type), type.Name);
    }

    if (execute.IsStatic ||
        execute.IsGenericMethod ||
        execute.IsAsync ||
        !execute.ReturnsVoid) {
      return Invalid(DiagnosticIds.INVALID_EXECUTE_SHAPE, LocationOf(execute), execute.Name);
    }

    var filters = Filters.Read(type);
    var state = new ParameterState(filters.Excluded);
    var parallel = ParallelClassifier.IsMarked(type);
    var parameters = ClassifyParameters(execute, parallel, state);
    AddInvalidChangeFilters(type, filters, state, cancellationToken);
    AddFileLocalTypes(type, state, cancellationToken);
    AddLookupConflicts(filters, state);
    var orders = OrderClassifier.Read(type, cancellationToken);
    state.Violations.AddRange(OrderClassifier.Errors(type, orders));
    if (state.Violations.Count != 0 ||
        !state.Generatable) {
      return new SystemClassification(null, state.Violations.ToImmutable(), ImmutableArray<Violation>.Empty);
    }

    AddRedundantFilters(filters, state, cancellationToken);
    state.Advisories.AddRange(OrderClassifier.Advice(type, orders,
      parameters.Any(static parameter => parameter.Kind == ParameterKind.Input)));
    if (parallel) {
      state.Advisories.AddRange(ParallelClassifier.SharedReferences(type));
    }

    return new SystemClassification(CreateModel(type, parameters.ToImmutable(), filters),
      ImmutableArray<Violation>.Empty, state.Advisories.ToImmutable());
  }

  private static ImmutableArray<ParameterModel>.Builder ClassifyParameters(IMethodSymbol execute, bool parallel,
    ParameterState state) {
    var parameters = ImmutableArray.CreateBuilder<ParameterModel>();
    foreach (var parameter in execute.Parameters)
      if (ClassifyParameter(parameter, state) is { } kind) {
        // A parameter that is fine on its own may still be something several threads cannot share.
        if (parallel &&
            ParallelClassifier.Rejects(kind) is { } shared) {
          state.Violations.Add(new Violation(shared, LocationOf(parameter), parameter.Name));
        }

        // An optional parameter, a buffer, or a lookup is modeled by its component, not by the wrapper it is
        // declared with.
        var modeled = IsWrapped(kind) ? ((INamedTypeSymbol)parameter.Type).TypeArguments[0] : parameter.Type;
        parameters.Add(new ParameterModel(kind, modeled.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
          parameter.Name) {
          Enableable = IsComponentKind(kind) && KnownTypes.Implements(modeled, KnownTypes.ENABLEABLE_INTERFACE)
        });
      }

    return parameters;
  }

  // Repeating a column in [WithAll] selects nothing new; it is harmless, so it is only a suggestion.
  private static void AddRedundantFilters(Filters filters, ParameterState state,
    CancellationToken cancellationToken) {
    foreach (var (component, attribute) in filters.Required)
      if (state.Columns.Contains(component) &&
          attribute.ApplicationSyntaxReference is { } reference) {
        state.Advisories.Add(new Violation(DiagnosticIds.REDUNDANT_FILTER,
          reference.GetSyntax(cancellationToken).GetLocation(), component.Name));
      }
  }

  private static bool IsComponentKind(ParameterKind kind)
    => kind is ParameterKind.ReadColumn or ParameterKind.WriteColumn or ParameterKind.OptionalRead
      or ParameterKind.OptionalWrite;

  private static bool IsWrapped(ParameterKind kind)
    => kind is ParameterKind.OptionalRead or ParameterKind.OptionalWrite or ParameterKind.ReadBuffer
         or ParameterKind.WriteBuffer ||
       IsLookup(kind);

  private static bool IsLookup(ParameterKind kind)
    => kind is ParameterKind.ReadLookup or ParameterKind.WriteLookup or ParameterKind.ReadBufferLookup
      or ParameterKind.WriteBufferLookup;

  // A change filter requires its component and watches its data. A tag has no data, unless it can be disabled,
  // and a component the system excludes is never there, so either filter would select nothing forever.
  private static void AddInvalidChangeFilters(INamedTypeSymbol type, Filters filters, ParameterState state,
    CancellationToken cancellationToken) {
    foreach (var (component, attribute) in filters.Watched)
      if (KnownTypes.HasAttribute(component, KnownTypes.TAG_ATTRIBUTE) &&
          !KnownTypes.Implements(component, KnownTypes.ENABLEABLE_INTERFACE) ||
          filters.Excluded.Contains(component)) {
        var location = attribute.ApplicationSyntaxReference is { } reference
          ? reference.GetSyntax(cancellationToken).GetLocation()
          : LocationOf(type);
        state.Violations.Add(new Violation(DiagnosticIds.INVALID_CHANGE_FILTER, location, component.Name));
      }
  }

  // The runner is nested in the system, so it can name the private types the system can, but it is in another file.
  // A file-local type in the signature of Execute is already a compiler error.
  private static void AddFileLocalTypes(INamedTypeSymbol type, ParameterState state,
    CancellationToken cancellationToken) {
    foreach (var attribute in type.GetAttributes())
      if (attribute.AttributeClass is { TypeArguments: [var argument] } attributeClass &&
          ComponentClassifier.IsFileLocal(argument) &&
          IsReadByRunner(attributeClass)) {
        var location = attribute.ApplicationSyntaxReference is { } reference
          ? reference.GetSyntax(cancellationToken).GetLocation()
          : LocationOf(type);
        state.Violations.Add(new Violation(DiagnosticIds.FILE_LOCAL_ARGUMENT, location,
          argument.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat)));
      }
  }

  // The attributes whose type argument generated code has to write.
  private static bool IsReadByRunner(INamedTypeSymbol attribute)
    => KnownTypes.Is(attribute, KnownTypes.WITH_ALL_ATTRIBUTE) ||
       KnownTypes.Is(attribute, KnownTypes.WITH_ANY_ATTRIBUTE) ||
       KnownTypes.Is(attribute, KnownTypes.WITH_NONE_ATTRIBUTE) ||
       KnownTypes.Is(attribute, KnownTypes.WITH_CHANGED_ATTRIBUTE) ||
       KnownTypes.Is(attribute, KnownTypes.RUN_BEFORE_ATTRIBUTE) ||
       KnownTypes.Is(attribute, KnownTypes.RUN_AFTER_ATTRIBUTE);

  // A lookup reaches rows the run has visited and rows it has not. If anything else in the system writes what it
  // reads, or uses what it writes, the result depends on the order of the rows, which is not specified. Checked
  // once every parameter is known, so the lookup is reported wherever the other use is declared.
  private static void AddLookupConflicts(Filters filters, ParameterState state) {
    foreach (var lookup in state.ReadLookups)
      if (state.Written.Contains(lookup.Key)) {
        state.Reject(DiagnosticIds.CONFLICTING_LOOKUP, lookup.Value);
      }

    foreach (var lookup in state.WriteLookups)
      if (state.Columns.Contains(lookup.Key) ||
          state.Optionals.Contains(lookup.Key) ||
          state.ReadLookups.ContainsKey(lookup.Key) ||
          filters.Watched.Any(watched => SymbolEqualityComparer.Default.Equals(watched.Component, lookup.Key))) {
        state.Reject(DiagnosticIds.CONFLICTING_LOOKUP, lookup.Value);
      }
  }

  private static IMethodSymbol? FindExecute(INamedTypeSymbol type) {
    IMethodSymbol? found = null;
    foreach (var member in type.GetMembers("Execute")) {
      if (member is not IMethodSymbol { MethodKind: MethodKind.Ordinary } method) {
        continue;
      }

      if (found is not null) {
        return null;
      }

      found = method;
    }

    return found;
  }

  private static ParameterKind? ClassifyParameter(IParameterSymbol parameter, ParameterState state) {
    if (KnownTypes.HasAttribute(parameter, KnownTypes.RESOURCE_ATTRIBUTE)) {
      return ClassifyResource(parameter, state);
    }

    if (KnownTypes.HasAttribute(parameter, KnownTypes.INPUT_ATTRIBUTE)) {
      // Unlike every other type the runner names, an input is in the signature of a public method, Run.
      if (parameter is not { RefKind: RefKind.In, Type.IsUnmanagedType: true } ||
          !ComponentClassifier.IsAtLeastAsAccessibleAs(parameter.Type, parameter.ContainingType)) {
        return state.Reject(DiagnosticIds.INVALID_INPUT, parameter);
      }

      // Every run copies its inputs once. The size is a lower bound, so this never fires on a small input.
      if (MinimumSize.Of(parameter.Type) > LARGE_INPUT_BYTES) {
        state.Advisories.Add(new Violation(DiagnosticIds.LARGE_INPUT, LocationOf(parameter), parameter.Name));
      }

      return ParameterKind.Input;
    }

    if (KnownTypes.Is(parameter.Type, KnownTypes.COMMAND_BUFFER)) {
      // The buffer is a reference the run only records into; one is enough, and it has nothing to pass back.
      if (state.HasCommands ||
          parameter.RefKind != RefKind.None) {
        return state.Reject(DiagnosticIds.INVALID_COMMANDS, parameter);
      }

      state.HasCommands = true;
      return ParameterKind.Commands;
    }

    if (parameter.Type is INamedTypeSymbol { TypeArguments: [INamedTypeSymbol component] } wrapper &&
        WrapperKind(wrapper) is { } kind) {
      return ClassifyWrapper(parameter, component, kind, state);
    }

    if (KnownTypes.Is(parameter.Type, KnownTypes.ENTITY)) {
      if (state.HasEntity ||
          parameter.RefKind is not (RefKind.None or RefKind.In)) {
        return state.Reject(DiagnosticIds.UNSUPPORTED_PARAMETER, parameter);
      }

      state.HasEntity = true;
      return parameter.RefKind == RefKind.In ? ParameterKind.EntityByReference : ParameterKind.Entity;
    }

    return parameter.Type is INamedTypeSymbol type &&
           (KnownTypes.HasAttribute(type, KnownTypes.COMPONENT_ATTRIBUTE) ||
            KnownTypes.HasAttribute(type, KnownTypes.TAG_ATTRIBUTE) ||
            KnownTypes.HasAttribute(type, KnownTypes.BUFFER_ELEMENT_ATTRIBUTE))
      ? ClassifyColumn(parameter, type, state)
      : state.Reject(DiagnosticIds.UNSUPPORTED_PARAMETER, parameter);
  }

  private static ParameterKind? WrapperKind(INamedTypeSymbol wrapper)
    => KnownTypes.Is(wrapper, KnownTypes.OPTIONAL_READ) ? ParameterKind.OptionalRead
      : KnownTypes.Is(wrapper, KnownTypes.OPTIONAL_WRITE) ? ParameterKind.OptionalWrite
      : KnownTypes.Is(wrapper, KnownTypes.READ_LOOKUP) ? ParameterKind.ReadLookup
      : KnownTypes.Is(wrapper, KnownTypes.WRITE_LOOKUP) ? ParameterKind.WriteLookup
      : KnownTypes.Is(wrapper, KnownTypes.READ_BUFFER) ? ParameterKind.ReadBuffer
      : KnownTypes.Is(wrapper, KnownTypes.WRITE_BUFFER) ? ParameterKind.WriteBuffer
      : KnownTypes.Is(wrapper, KnownTypes.READ_BUFFER_LOOKUP) ? ParameterKind.ReadBufferLookup
      : KnownTypes.Is(wrapper, KnownTypes.WRITE_BUFFER_LOOKUP) ? ParameterKind.WriteBufferLookup
      : null;

  // What a wrapper holds is a reference already, so all of them are passed by value.
  private static ParameterKind? ClassifyWrapper(IParameterSymbol parameter, INamedTypeSymbol component,
    ParameterKind kind, ParameterState state) {
    if (ComponentClassifier.Classify(component).Violations.Length != 0) {
      // The component declaration is itself invalid and carries its own error; do not cascade one here.
      state.Generatable = false;
      return null;
    }

    if (kind is ParameterKind.OptionalRead or ParameterKind.OptionalWrite or ParameterKind.ReadLookup
          or ParameterKind.WriteLookup &&
        KnownTypes.HasAttribute(component, KnownTypes.BUFFER_ELEMENT_ATTRIBUTE)) {
      return state.Reject(DiagnosticIds.BUFFER_AS_COMPONENT, parameter);
    }

    if (parameter.RefKind != RefKind.None) {
      return state.Reject(DiagnosticIds.INVALID_OPTIONAL, parameter);
    }

    return IsLookup(kind)
      ? ClassifyLookup(parameter, component, kind, state)
      : kind is ParameterKind.ReadBuffer or ParameterKind.WriteBuffer
        ? ClassifyBuffer(parameter, component, kind, state)
        : ClassifyOptional(parameter, component, kind, state);
  }

  // A resource is a reference into the World, never a copy, so its size is no concern and the same type may also
  // be a column or an input. Two parameters of one resource type would alias the same memory.
  private static ParameterKind? ClassifyResource(IParameterSymbol parameter, ParameterState state) {
    if (parameter.RefKind is not (RefKind.In or RefKind.Ref) ||
        !parameter.Type.IsUnmanagedType ||
        KnownTypes.HasAttribute(parameter, KnownTypes.INPUT_ATTRIBUTE)) {
      return state.Reject(DiagnosticIds.INVALID_RESOURCE, parameter);
    }

    if (!state.Resources.Add(parameter.Type)) {
      return state.Reject(DiagnosticIds.DUPLICATE_RESOURCE, parameter);
    }

    return parameter.RefKind == RefKind.Ref ? ParameterKind.WriteResource : ParameterKind.ReadResource;
  }

  // An optional component follows the rules of a column, except that the wrapper is already a reference and is
  // passed by value. It takes no part in the selection, so a filter that requires the component is allowed.
  private static ParameterKind? ClassifyOptional(IParameterSymbol parameter, INamedTypeSymbol component,
    ParameterKind kind, ParameterState state) {
    if (KnownTypes.HasAttribute(component, KnownTypes.TAG_ATTRIBUTE)) {
      return state.Reject(DiagnosticIds.TAG_AS_DATA, parameter);
    }

    if (state.Columns.Contains(component) ||
        !state.Optionals.Add(component)) {
      return state.Reject(DiagnosticIds.DUPLICATE_COMPONENT, parameter);
    }

    if (kind == ParameterKind.OptionalWrite) {
      state.Written.Add(component);
    }

    return state.Excluded.Contains(component) ? state.Reject(DiagnosticIds.EXCLUDED_COMPONENT, parameter) : kind;
  }

  // The buffer of the row is a column whose value is a list: the entity must have it, and nothing else in the
  // signature may reach the same one.
  private static ParameterKind? ClassifyBuffer(IParameterSymbol parameter, INamedTypeSymbol element,
    ParameterKind kind, ParameterState state) {
    if (!state.Columns.Add(element)) {
      return state.Reject(DiagnosticIds.DUPLICATE_COMPONENT, parameter);
    }

    if (kind == ParameterKind.WriteBuffer) {
      state.Written.Add(element);
    }

    return state.Excluded.Contains(element) ? state.Reject(DiagnosticIds.EXCLUDED_COMPONENT, parameter) : kind;
  }

  // A lookup names a component of other entities, so no filter on the selected ones contradicts it. Reading
  // accepts a tag, because whether an entity has one is worth asking; there is nothing in it to write.
  private static ParameterKind? ClassifyLookup(IParameterSymbol parameter, INamedTypeSymbol component,
    ParameterKind kind, ParameterState state) {
    var writes = kind is ParameterKind.WriteLookup or ParameterKind.WriteBufferLookup;
    if (writes &&
        KnownTypes.HasAttribute(component, KnownTypes.TAG_ATTRIBUTE)) {
      return state.Reject(DiagnosticIds.TAG_AS_DATA, parameter);
    }

    var lookups = writes ? state.WriteLookups : state.ReadLookups;
    if (lookups.ContainsKey(component)) {
      return state.Reject(DiagnosticIds.DUPLICATE_COMPONENT, parameter);
    }

    lookups.Add(component, parameter);
    return kind;
  }

  private static ParameterKind? ClassifyColumn(IParameterSymbol parameter, INamedTypeSymbol type,
    ParameterState state) {
    if (ComponentClassifier.Classify(type).Violations.Length != 0) {
      // The component declaration is itself invalid and carries its own error; do not cascade one here.
      state.Generatable = false;
      return null;
    }

    if (KnownTypes.HasAttribute(type, KnownTypes.BUFFER_ELEMENT_ATTRIBUTE)) {
      return state.Reject(DiagnosticIds.BUFFER_AS_COMPONENT, parameter);
    }

    // Accessibility is not checked: the runner is nested in the system, which can already name the type.
    if (KnownTypes.HasAttribute(type, KnownTypes.TAG_ATTRIBUTE)) {
      return state.Reject(DiagnosticIds.TAG_AS_DATA, parameter);
    }

    if (parameter.RefKind == RefKind.None) {
      return state.Reject(DiagnosticIds.COMPONENT_BY_VALUE, parameter);
    }

    if (parameter.RefKind is not (RefKind.Ref or RefKind.In)) {
      return state.Reject(DiagnosticIds.UNSUPPORTED_PARAMETER, parameter);
    }

    if (state.Optionals.Contains(type) ||
        !state.Columns.Add(type)) {
      return state.Reject(DiagnosticIds.DUPLICATE_COMPONENT, parameter);
    }

    if (state.Excluded.Contains(type)) {
      return state.Reject(DiagnosticIds.EXCLUDED_COMPONENT, parameter);
    }

    if (parameter.RefKind == RefKind.In) {
      return ParameterKind.ReadColumn;
    }

    state.Written.Add(type);
    return ParameterKind.WriteColumn;
  }

  private static SystemModel CreateModel(INamedTypeSymbol type, ImmutableArray<ParameterModel> parameters,
    Filters filters) {
    var containers = ImmutableArray.CreateBuilder<string>();
    var hint = type.Name;
    for (var container = type.ContainingType; container is not null; container = container.ContainingType) {
      containers.Insert(0, "partial " + KnownTypes.KeywordOf(container) + " " + container.Name);
      hint = container.Name + "." + hint;
    }

    var containingNamespace = type.ContainingNamespace.IsGlobalNamespace
      ? string.Empty
      : type.ContainingNamespace.ToDisplayString();
    if (containingNamespace.Length != 0) {
      hint = containingNamespace + "." + hint;
    }

    return new SystemModel(containingNamespace, new EquatableArray<string>(containers.ToImmutable()),
      KnownTypes.KeywordOf(type), type.Name,
      hint, new EquatableArray<ParameterModel>(parameters), filters.All, filters.Any, filters.None) {
      Changed = filters.Changed,
      RunBefore = filters.RunBefore,
      RunAfter = filters.RunAfter,
      Parallel = ParallelClassifier.IsMarked(type),
      // An optional component is no term of the selection, so on its own it asks for no row check.
      RowFilter = filters.HasEnableable || parameters.Any(static parameter
        => parameter is { Enableable: true, Kind: ParameterKind.ReadColumn or ParameterKind.WriteColumn })
    };
  }

  private static bool HasSystemShape(INamedTypeSymbol type, CancellationToken cancellationToken) {
    if (type.TypeKind != TypeKind.Struct ||
        !type.IsReadOnly ||
        type.IsGenericType ||
        type.IsFileLocal ||
        !KnownTypes.Implements(type, KnownTypes.SYSTEM_INTERFACE) ||
        !KnownTypes.IsPartial(type, cancellationToken)) {
      return false;
    }

    // Generated code reopens every containing type, so each must be partial and non-generic. It is in another file,
    // where a partial declaration of a file-local type would declare a different one.
    for (var container = type.ContainingType; container is not null; container = container.ContainingType)
      if (container.IsGenericType ||
          container.IsFileLocal ||
          !KnownTypes.IsPartial(container, cancellationToken)) {
        return false;
      }

    return true;
  }

  private static Location LocationOf(ISymbol symbol)
    => symbol.Locations.Length == 0 ? Location.None : symbol.Locations[0];

  private static SystemClassification Invalid(string id, Location location, string subject)
    => new(null, ImmutableArray.Create(new Violation(id, location, subject)), ImmutableArray<Violation>.Empty);

  /// <summary>Mutable bookkeeping while the parameters of one Execute are classified.</summary>
  private sealed class ParameterState(HashSet<ITypeSymbol> excluded) {
    /// <summary>The components and the buffers that every selected entity has.</summary>
    internal HashSet<ITypeSymbol> Columns { get; } = new(SymbolEqualityComparer.Default);

    internal HashSet<ITypeSymbol> Resources { get; } = new(SymbolEqualityComparer.Default);

    internal HashSet<ITypeSymbol> Optionals { get; } = new(SymbolEqualityComparer.Default);

    /// <summary>The columns, optional components, and buffers the system writes.</summary>
    internal HashSet<ITypeSymbol> Written { get; } = new(SymbolEqualityComparer.Default);

    internal Dictionary<ITypeSymbol, IParameterSymbol> ReadLookups { get; } = new(SymbolEqualityComparer.Default);

    internal Dictionary<ITypeSymbol, IParameterSymbol> WriteLookups { get; } = new(SymbolEqualityComparer.Default);

    internal HashSet<ITypeSymbol> Excluded { get; } = excluded;

    internal ImmutableArray<Violation>.Builder Violations { get; } = ImmutableArray.CreateBuilder<Violation>();

    internal ImmutableArray<Violation>.Builder Advisories { get; } = ImmutableArray.CreateBuilder<Violation>();

    internal bool HasEntity { get; set; }

    internal bool HasCommands { get; set; }

    internal bool Generatable { get; set; } = true;

    internal ParameterKind? Reject(string id, IParameterSymbol parameter) {
      Violations.Add(new Violation(id, LocationOf(parameter), parameter.Name));
      return null;
    }
  }

  /// <summary>The declared filters of a system, sorted so emission is deterministic.</summary>
  private sealed class Filters(
    EquatableArray<string> all,
    EquatableArray<string> any,
    EquatableArray<string> none,
    HashSet<ITypeSymbol> excluded,
    ImmutableArray<(ITypeSymbol Component, AttributeData Attribute)> required
  ) {
    /// <summary>Every [WithAll] application, kept with its attribute so a redundant one can be located.</summary>
    internal ImmutableArray<(ITypeSymbol Component, AttributeData Attribute)> Required { get; } = required;

    internal EquatableArray<string> All { get; } = all;

    internal EquatableArray<string> Any { get; } = any;

    internal EquatableArray<string> None { get; } = none;

    internal HashSet<ITypeSymbol> Excluded { get; } = excluded;

    internal EquatableArray<string> Changed { get; private init; }

    /// <summary>Whether any filter names a type that can be disabled per entity.</summary>
    internal bool HasEnableable { get; private init; }

    /// <summary>Every [WithChanged] application, kept with its attribute so an invalid one can be located.</summary>
    internal ImmutableArray<(ITypeSymbol Component, AttributeData Attribute)> Watched { get; private init; } =
      ImmutableArray<(ITypeSymbol Component, AttributeData Attribute)>.Empty;

    /// <summary>The systems this one declares that it runs before; a constraint, not a term of the selection.</summary>
    internal EquatableArray<string> RunBefore { get; private init; }

    /// <summary>The systems this one declares that it runs after.</summary>
    internal EquatableArray<string> RunAfter { get; private init; }

    internal static Filters Read(INamedTypeSymbol type) {
      var runBefore = new SortedSet<string>(StringComparer.Ordinal);
      var runAfter = new SortedSet<string>(StringComparer.Ordinal);
      var changed = ImmutableArray.CreateBuilder<string>();
      var watched = ImmutableArray.CreateBuilder<(ITypeSymbol Component, AttributeData Attribute)>();
      var hasEnableable = false;
      var all = ImmutableArray.CreateBuilder<string>();
      var any = ImmutableArray.CreateBuilder<string>();
      var none = ImmutableArray.CreateBuilder<string>();
      var excluded = new HashSet<ITypeSymbol>(SymbolEqualityComparer.Default);
      var required = ImmutableArray.CreateBuilder<(ITypeSymbol Component, AttributeData Attribute)>();
      foreach (var attribute in type.GetAttributes()) {
        if (attribute.AttributeClass is not { TypeArguments.Length: 1 } attributeClass) {
          continue;
        }

        var argument = attributeClass.TypeArguments[0];
        var name = argument.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        if (KnownTypes.Is(attributeClass, KnownTypes.WITH_ALL_ATTRIBUTE)) {
          all.Add(name);
          required.Add((argument, attribute));
        }
        else if (KnownTypes.Is(attributeClass, KnownTypes.WITH_ANY_ATTRIBUTE)) {
          any.Add(name);
        }
        else if (KnownTypes.Is(attributeClass, KnownTypes.WITH_NONE_ATTRIBUTE)) {
          none.Add(name);
          excluded.Add(argument);
        }
        else if (KnownTypes.Is(attributeClass, KnownTypes.WITH_CHANGED_ATTRIBUTE)) {
          changed.Add(name);
          watched.Add((argument, attribute));
        }
        else {
          // Order constraints name systems, not components, so they stop here.
          if (KnownTypes.Is(attributeClass, KnownTypes.RUN_BEFORE_ATTRIBUTE)) {
            runBefore.Add(name);
          }
          else if (KnownTypes.Is(attributeClass, KnownTypes.RUN_AFTER_ATTRIBUTE)) {
            runAfter.Add(name);
          }

          continue;
        }

        hasEnableable |= KnownTypes.Implements(argument, KnownTypes.ENABLEABLE_INTERFACE);
      }

      changed.Sort(StringComparer.Ordinal);
      all.Sort(StringComparer.Ordinal);
      any.Sort(StringComparer.Ordinal);
      none.Sort(StringComparer.Ordinal);
      return new Filters(new EquatableArray<string>(all.ToImmutable()), new EquatableArray<string>(any.ToImmutable()),
        new EquatableArray<string>(none.ToImmutable()), excluded, required.ToImmutable()) {
        Changed = new EquatableArray<string>(changed.ToImmutable()),
        Watched = watched.ToImmutable(),
        HasEnableable = hasEnableable,
        RunBefore = new EquatableArray<string>(runBefore.ToImmutableArray()),
        RunAfter = new EquatableArray<string>(runAfter.ToImmutableArray())
      };
    }
  }
}

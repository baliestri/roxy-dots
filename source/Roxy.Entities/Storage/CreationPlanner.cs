// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Diagnostics;
using Roxy.Entities.Registration;

namespace Roxy.Entities.Storage;

/// <summary>
///   Finds where an entity created with a whole set of components goes. Only the archetype of the whole set is
///   created, never the ones of its parts.
/// </summary>
internal sealed class CreationPlanner {
  private readonly PreparationFaults? _faults;
  private readonly ArchetypeRegistry _registry;

  internal CreationPlanner(ArchetypeRegistry registry, PreparationFaults? faults = null) {
    ArgumentNullException.ThrowIfNull(registry);
    _registry = registry;
    _faults = faults;
  }

  /// <summary>The set without components, from which every other one is reached.</summary>
  internal CreationSet Empty { get; } = new();

  /// <summary>The set with one more component, or null when it already has that component.</summary>
  internal CreationSet? Extend(CreationSet set, ComponentTypeId component) {
    if (set.Find(component) is { } known) {
      return known;
    }

    return set.Contains(component) ? null : set.Extend(_registry.Resolve(component));
  }

  /// <summary>The plan of a set, prepared the first time it is asked for. A failure leaves the set without one.</summary>
  internal CreationPlan Prepare(CreationSet set) {
    if (set.Plan is { } existing) {
      return existing;
    }

    var components = new RegisteredComponent[set.Count];
    var ids = new ComponentTypeId[set.Count];
    for (var current = set; current.Previous is not null; current = current.Previous) {
      components[current.Count - 1] = current.Component;
      ids[current.Count - 1] = current.Component.Id;
    }

    var plan = new CreationPlan(_registry.GetOrCreate(ids), components);
    _faults?.Before(PreparationStage.CreationPlan);
    set.Plan = plan;
    return plan;
  }
}

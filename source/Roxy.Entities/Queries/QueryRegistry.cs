// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under zlib license.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Diagnostics;
using Roxy.Entities.Storage;

namespace Roxy.Entities.Queries;

internal sealed class QueryRegistry(ComponentRegistry components, PreparationFaults faults) {
  private readonly List<QueryPlan> _plans = [];

  internal int Count => _plans.Count;
  internal int BindingCount { get; private set; }
  internal long GrowthEvents { get; private set; }

  internal QueryPlan Prepare(QueryDefinition definition, IReadOnlyList<Archetype> archetypes) {
    ArgumentNullException.ThrowIfNull(definition);
    if (!ReferenceEquals(definition.Components, components)) {
      throw new ArgumentException("Query definition belongs to another component registry.", nameof(definition));
    }

    var id = checked(_plans.Count + 1);
    faults.Before(PreparationStage.QueryPlan);
    var plan = new QueryPlan(this, id, definition);
    foreach (var archetype in archetypes) {
      if (!QueryMatcher.Matches(archetype.Signature, definition.Selector)) {
        continue;
      }

      faults.Before(PreparationStage.QueryBinding);
      var binding = new QueryArchetypeBinding(archetype, definition.Access, definition.Changed);
      plan.EnsureBindingCapacity(checked(plan.Bindings.Count + 1));
      plan.PublishBinding(binding);
    }

    var bindingCount = checked(BindingCount + plan.Bindings.Count);
    var before = _plans.Capacity;
    _plans.EnsureCapacity(id);
    if (_plans.Capacity != before) {
      OnGrowth();
    }

    faults.Before(PreparationStage.QueryPublication);
    _plans.Add(plan);
    BindingCount = bindingCount;
    return plan;
  }

  internal QueryArchetypeUpdate[] PrepareArchetype(Archetype archetype) {
    var count = 0;
    foreach (var plan in _plans)
      if (QueryMatcher.Matches(archetype.Signature, plan.Definition.Selector)) {
        count = checked(count + 1);
      }

    _ = checked(BindingCount + count);
    var updates = new QueryArchetypeUpdate[count];
    var index = 0;
    foreach (var plan in _plans) {
      if (!QueryMatcher.Matches(archetype.Signature, plan.Definition.Selector)) {
        continue;
      }

      var capacity = checked(plan.Bindings.Count + 1);
      faults.Before(PreparationStage.QueryBinding);
      var binding = new QueryArchetypeBinding(archetype, plan.Definition.Access, plan.Definition.Changed);
      plan.EnsureBindingCapacity(capacity);
      updates[index++] = new QueryArchetypeUpdate(plan, binding);
    }

    return updates;
  }

  internal void PublishArchetype(ReadOnlySpan<QueryArchetypeUpdate> updates) {
    foreach (var update in updates)
      update.Plan.PublishBinding(update.Binding);

    // The total was checked before any archetype publication.
    BindingCount += updates.Length;
  }

  internal void Validate(QueryPlan plan) {
    ArgumentNullException.ThrowIfNull(plan);
    if (plan.Id <= 0 ||
        plan.Id > _plans.Count ||
        !ReferenceEquals(_plans[plan.Id - 1], plan)) {
      throw new ArgumentException("Query plan is not published in this registry.", nameof(plan));
    }
  }

  internal void ValidateBindings(IReadOnlyList<Archetype> archetypes) {
    var total = 0;
    foreach (var plan in _plans) {
      Validate(plan);
      var seen = new HashSet<Archetype>();
      foreach (var binding in plan.Bindings) {
        var archetype = binding.Archetype;
        if (archetype.Id == 0 ||
            archetype.Id > (uint)archetypes.Count ||
            !ReferenceEquals(archetypes[(int)archetype.Id - 1], archetype) ||
            !QueryMatcher.Matches(archetype.Signature, plan.Definition.Selector) ||
            !seen.Add(archetype)) {
          throw new InvalidOperationException("Query binding has an unpublished, duplicate or incompatible archetype.");
        }

        var entries = plan.Definition.Access.Entries;
        var columns = binding.Columns;
        if (entries.Length != columns.Length) {
          throw new InvalidOperationException("Query binding has incorrect column permissions.");
        }

        for (var index = 0; index < entries.Length; index++) {
          var entry = entries[index];
          var column = columns[index];
          var component = components.Resolve(entry.Id);
          var present = archetype.Layout.TryGetColumn(entry.Id, out var layout);
          if (component.IsTag ||
              entry.Mode is not (QueryAccessMode.Read or QueryAccessMode.Write) ||
              column.Id != entry.Id ||
              column.Mode != entry.Mode ||
              column.Present != present ||
              // Only an optional entry may be bound to an archetype that lacks the component.
              !present && !entry.Optional ||
              present && (column.Column != layout || column.Column.ElementSize != component.StorageSize)) {
            throw new InvalidOperationException("Query binding has incorrect column authorization or layout.");
          }
        }
      }

      foreach (var archetype in archetypes)
        if (QueryMatcher.Matches(archetype.Signature, plan.Definition.Selector) != seen.Contains(archetype)) {
          throw new InvalidOperationException("Query binding is missing a matching archetype.");
        }

      total = checked(total + plan.Bindings.Count);
    }

    if (total != BindingCount) {
      throw new InvalidOperationException("Published query binding count is inconsistent.");
    }
  }

  internal void OnGrowth() {
    if (GrowthEvents != long.MaxValue) {
      GrowthEvents++;
    }
  }
}

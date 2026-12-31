// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.InteropServices;
using Roxy.Entities.Diagnostics;
using Roxy.Entities.Registration;

namespace Roxy.Entities.Storage;

internal sealed class TransitionPlanner {
  private readonly Dictionary<(uint Source, int Component, bool Add), TransitionPlan> _cache = [];
  private readonly PreparationFaults? _faults;
  private readonly ArchetypeRegistry _registry;

  internal TransitionPlanner(ArchetypeRegistry registry, PreparationFaults? faults = null) {
    ArgumentNullException.ThrowIfNull(registry);
    _registry = registry;
    _faults = faults;
  }

  internal TransitionPlan Add(Archetype source, RegisteredComponent component)
    => GetOrCreate(source, component, true);

  internal TransitionPlan Remove(Archetype source, RegisteredComponent component)
    => GetOrCreate(source, component, false);

  /// <summary>
  ///   Where an entity with cleanup components goes when it is destroyed: the archetype of those components and the tag.
  /// </summary>
  internal TransitionPlan Destroy(Archetype source) {
    _registry.Validate(source);
    // No component has the default identifier, so it stands for all the ones that leave.
    var key = (source.Id, default(ComponentTypeId).Value, false);
    if (_cache.TryGetValue(key, out var existing)) {
      return existing;
    }

    if (!source.HasCleanup ||
        source.IsAwaitingCleanup) {
      throw new InvalidOperationException("Archetype has nothing to clean up, or already awaits it.");
    }

    var ids = new List<ComponentTypeId>(source.Signature.Ids.Length + 1);
    foreach (var id in source.Signature.Ids)
      if (_registry.Resolve(id).IsCleanup) {
        ids.Add(id);
      }

    ids.Add(_registry.AwaitingCleanup);
    return Publish(key, source, CollectionsMarshal.AsSpan(ids));
  }

  /// <summary>
  ///   Where the copies of a living entity go: its archetype, without the cleanup components. The columns of the
  ///   destination are the ones that are copied, in the same order.
  /// </summary>
  internal TransitionPlan Clone(Archetype source) {
    _registry.Validate(source);
    // The other key that no component has.
    var key = (source.Id, default(ComponentTypeId).Value, true);
    if (_cache.TryGetValue(key, out var existing)) {
      return existing;
    }

    if (source.IsAwaitingCleanup) {
      throw new InvalidOperationException("Archetype awaits cleanup.");
    }

    var ids = new List<ComponentTypeId>(source.Signature.Ids.Length);
    foreach (var id in source.Signature.Ids)
      if (!_registry.Resolve(id).IsCleanup) {
        ids.Add(id);
      }

    return Publish(key, source, CollectionsMarshal.AsSpan(ids));
  }

  private TransitionPlan GetOrCreate(Archetype source, RegisteredComponent component, bool add) {
    _registry.Validate(source);
    var local = _registry.Resolve(component.Id);
    if (component != local) {
      throw new ArgumentException("Component metadata does not match this registry.", nameof(component));
    }

    if (source.Contains(component.Id) == add) {
      throw new InvalidOperationException(add ? "Component is already present." : "Component is absent.");
    }

    var key = (source.Id, component.Id.Value, add);
    if (_cache.TryGetValue(key, out var existing)) {
      return existing;
    }

    return Publish(key, source, MergeIds(source.Signature.Ids, component.Id, add));
  }

  private TransitionPlan Publish((uint Source, int Component, bool Add) key, Archetype source,
    ReadOnlySpan<ComponentTypeId> ids) {
    var destination = _registry.GetOrCreate(ids);
    var plan = CreatePlan(source, destination);
    _cache.EnsureCapacity(checked(_cache.Count + 1));
    _faults?.Before(PreparationStage.Transition);
    _cache.Add(key, plan);
    return plan;
  }

  private static ComponentTypeId[] MergeIds(ReadOnlySpan<ComponentTypeId> source, ComponentTypeId component, bool add) {
    var ids = new ComponentTypeId[checked(source.Length + (add ? 1 : -1))];
    var index = 0;
    var inserted = false;
    foreach (var id in source) {
      switch (add) {
        case false when id == component:
          continue;
        case true when !inserted && component.Value < id.Value:
          ids[index++] = component;
          inserted = true;
          break;
      }

      ids[index++] = id;
    }

    if (add && !inserted) {
      ids[index] = component;
    }

    return ids;
  }

  private TransitionPlan CreatePlan(Archetype source, Archetype destination) {
    var sourceColumns = source.Layout.Columns;
    var destinationColumns = destination.Layout.Columns;
    var copies = new CopyOperation[Math.Min(sourceColumns.Length, destinationColumns.Length)];
    var sourceIndex = 0;
    var destinationIndex = 0;
    var count = 0;
    while (sourceIndex < sourceColumns.Length &&
           destinationIndex < destinationColumns.Length) {
      var from = sourceColumns[sourceIndex];
      var to = destinationColumns[destinationIndex];
      if (from.Id == to.Id) {
        copies[count++] = new CopyOperation(from.Offset, to.Offset, _registry.Resolve(from.Id).StorageSize);
        sourceIndex++;
        destinationIndex++;
      }
      else if (from.Id.Value < to.Id.Value) {
        sourceIndex++;
      }
      else {
        destinationIndex++;
      }
    }

    var enableCopies = new List<(EnableColumnLayout Source, EnableColumnLayout Destination)>();
    var enableDefaults = new List<EnableColumnLayout>();
    foreach (var to in destination.Layout.EnableColumns)
      if (source.Layout.TryGetEnableColumn(to.Id, out var from)) {
        enableCopies.Add((from, to));
      }
      else {
        enableDefaults.Add(to);
      }

    return new TransitionPlan(destination, copies.AsSpan(0, count)) {
      EnableCopies = CollectionsMarshal.AsSpan(enableCopies), EnableDefaults = CollectionsMarshal.AsSpan(enableDefaults)
    };
  }
}

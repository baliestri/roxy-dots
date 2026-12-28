// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Registration;

namespace Roxy.Entities;

/// <summary>An immutable registry with identifiers local to its owning runtime.</summary>
public sealed class ComponentRegistry {
  private readonly HashSet<string> _ambiguousNames = new(StringComparer.Ordinal);
  private readonly RegisteredComponent[] _byId;
  private readonly Dictionary<string, RegisteredComponent> _byName;
  private readonly Dictionary<object, RegisteredComponent> _byType;
  private readonly SavedTypeResolver<RegisteredComponent> _saved;

  internal ComponentRegistry(Dictionary<object, RegisteredComponent> registrations, FormerNames? formerNames = null) {
    _byType = new Dictionary<object, RegisteredComponent>(registrations, ReferenceEqualityComparer.Instance);
    _byId = new RegisteredComponent[checked(_byType.Count + 1)];
    _byName = new Dictionary<string, RegisteredComponent>(_byType.Count, StringComparer.Ordinal);
    foreach (var component in registrations.Values) {
      _byId[component.Id.Value] = component;
      if (!_byName.TryAdd(component.DisplayName, component)) {
        _ambiguousNames.Add(component.DisplayName);
      }
    }

    // Every command that is recorded looks its type up here, and one more entry can make that slower.
    if (_byType.Remove(ComponentKey<AwaitingCleanup>.Value, out var awaitingCleanup)) {
      AwaitingCleanup = awaitingCleanup;
    }

    _saved = new SavedTypeResolver<RegisteredComponent>(registrations.Values,
      formerNames ?? new FormerNames("component"));
  }

  /// <summary>
  ///   The number of registered component types, tags included. <see cref="Entities.AwaitingCleanup" />, which every
  ///   runtime has, is not counted.
  /// </summary>
  public int Count => _byType.Count;

  /// <summary>The number of identifiers, which start at one, plus one.</summary>
  internal int IdLimit => _byId.Length;

  /// <summary>The tag of the entities that await cleanup, or the default value in a registry without it.</summary>
  internal RegisteredComponent AwaitingCleanup { get; }

  /// <summary>Whether <typeparamref name="T" /> is registered, as a component or as a tag.</summary>
  public bool Contains<T>() where T : unmanaged, IComponent
    => RegisteredComponent.IsReserved<T>() ? AwaitingCleanup != default : _byType.ContainsKey(ComponentKey<T>.Value);

  internal RegisteredComponent Resolve<T>() where T : unmanaged, IComponent {
    if (RegisteredComponent.IsReserved<T>() &&
        AwaitingCleanup != default) {
      return AwaitingCleanup;
    }

    if (!_byType.TryGetValue(ComponentKey<T>.Value, out var component)) {
      throw new InvalidOperationException("Component type is not registered in this runtime.");
    }

    return component;
  }

  internal RegisteredComponent Resolve(ComponentTypeId id) {
    if (id.Value <= 0 ||
        id.Value >= _byId.Length) {
      throw new ArgumentOutOfRangeException(nameof(id), id, "Component identifier is outside this registry.");
    }

    return _byId[id.Value];
  }

  internal bool HasAmbiguousName(string displayName)
    => _ambiguousNames.Contains(displayName);

  /// <summary>Finds what a component of a snapshot becomes, and fails when nothing was declared for it.</summary>
  internal RestoredType<RegisteredComponent> ResolveSaved(in SavedSchema saved)
    => _saved.Resolve(in saved, TryResolveByName(saved.Name, out var registered) ? registered : null);

  private bool TryResolveByName(string displayName, out RegisteredComponent component) {
    if (_ambiguousNames.Contains(displayName)) {
      throw new InvalidOperationException($"Component display name '{displayName}' is registered to multiple types.");
    }

    return _byName.TryGetValue(displayName, out component);
  }
}

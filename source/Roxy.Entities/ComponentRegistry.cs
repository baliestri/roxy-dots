// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Registration;

namespace Roxy.Entities;

/// <summary>An immutable registry with identifiers local to its owning runtime.</summary>
public sealed class ComponentRegistry {
  private readonly RegisteredComponent[] _byId;
  private readonly Dictionary<object, RegisteredComponent> _byType;

  internal ComponentRegistry(Dictionary<object, RegisteredComponent> registrations) {
    _byType = new Dictionary<object, RegisteredComponent>(registrations, ReferenceEqualityComparer.Instance);
    _byId = new RegisteredComponent[checked(_byType.Count + 1)];
    foreach (var component in _byType.Values) _byId[component.Id.Value] = component;
  }

  public int Count => _byType.Count;

  public bool Contains<T>() where T : unmanaged, IComponent
    => _byType.ContainsKey(ComponentKey<T>.Value);

  internal RegisteredComponent Resolve<T>() where T : unmanaged, IComponent {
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
}

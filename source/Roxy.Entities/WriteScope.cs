// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under zlib license.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Access;

namespace Roxy.Entities;

/// <summary>An exclusive write acquisition. Copies share the same generational lifetime.</summary>
public readonly ref struct WriteScope {
  private readonly World? _owner;
  private readonly AccessToken _token;

  internal WriteScope(World owner, AccessToken token) {
    _owner = owner;
    _token = token;
  }

  /// <summary>Borrows mutable component data until this acquisition is disposed.</summary>
  public ref T Get<T>(Entity entity) where T : unmanaged, IComponent
    => ref Owner.GetWrite<T>(_token, entity);

  public void Set<T>(Entity entity, in T value) where T : unmanaged, IComponent {
    var snapshot = value;
    Owner.GetWrite<T>(_token, entity) = snapshot;
  }

  public bool Has<T>(Entity entity) where T : unmanaged, IComponent
    => Owner.Has<T>(_token, entity);

  /// <summary>
  ///   Borrows the mutable World resource of type <typeparamref name="T" /> until this acquisition is disposed.
  /// </summary>
  public ref T Resource<T>() where T : unmanaged
    => ref Owner.GetResource<T>(_token, AccessKind.Write);

  public void Dispose()
    => _owner?.Release(_token);

  private World Owner => _owner ?? throw new InvalidOperationException("Scope has no owning World.");
}

// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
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

  /// <summary>
  ///   Borrows the buffer of an entity for writing until this acquisition is disposed, which counts as a change of it.
  ///   Fails when the entity is not alive or lacks it.
  /// </summary>
  public WriteBuffer<T> GetBuffer<T>(Entity entity) where T : unmanaged, IBufferElement {
    var header = Owner.GetBuffer<T>(_token, entity, AccessKind.Write, out var inlineCapacity);
    return new WriteBuffer<T>(Owner, _token, header, inlineCapacity);
  }

  /// <summary>Replaces the data of <typeparamref name="T" /> on the entity. It never adds the component.</summary>
  public void Set<T>(Entity entity, in T value) where T : unmanaged, IComponent {
    var snapshot = value;
    Owner.GetWrite<T>(_token, entity) = snapshot;
  }

  /// <inheritdoc cref="ReadScope.Has{T}" />
  public bool Has<T>(Entity entity) where T : unmanaged, IComponent
    => Owner.Has<T>(_token, entity);

  /// <summary>Whether <typeparamref name="T" /> is enabled on the entity. It fails when the entity lacks it.</summary>
  public bool IsEnabled<T>(Entity entity) where T : unmanaged, IEnableableComponent
    => Owner.IsEnabled<T>(_token, entity);

  /// <summary>
  ///   Enables or disables <typeparamref name="T" /> on the entity without moving it. A disabled component keeps
  ///   its data, and <see cref="Has{T}" /> and <see cref="Get{T}" /> do not change.
  /// </summary>
  public void SetEnabled<T>(Entity entity, bool enabled) where T : unmanaged, IEnableableComponent
    => Owner.SetEnabled<T>(_token, entity, enabled);

  /// <summary>
  ///   Borrows the mutable World resource of type <typeparamref name="T" /> until this acquisition is disposed.
  /// </summary>
  public ref T Resource<T>() where T : unmanaged
    => ref Owner.GetResource<T>(_token, AccessKind.Write);

  /// <summary>Ends the access. Disposing it again does nothing.</summary>
  public void Dispose()
    => _owner?.Release(_token);

  private World Owner => _owner ?? throw new InvalidOperationException("Scope has no owning World.");
}

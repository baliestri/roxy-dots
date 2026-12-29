// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Access;

namespace Roxy.Entities;

/// <summary>A read acquisition. Copies share the same generational lifetime.</summary>
public readonly ref struct ReadScope {
  private readonly World? _owner;
  private readonly AccessToken _token;

  internal ReadScope(World owner, AccessToken token) {
    _owner = owner;
    _token = token;
  }

  /// <summary>Borrows component data until this acquisition is disposed.</summary>
  public ref readonly T Get<T>(Entity entity) where T : unmanaged, IComponent
    => ref Owner.GetRead<T>(_token, entity);

  /// <summary>
  ///   Borrows the buffer of an entity until this acquisition is disposed. Fails when the entity is not alive or lacks
  ///   it.
  /// </summary>
  public ReadBuffer<T> GetBuffer<T>(Entity entity) where T : unmanaged, IBufferElement
    => new(Owner.GetBuffer<T>(_token, entity, AccessKind.Read, out var _));

  /// <summary>
  ///   Whether the entity has <typeparamref name="T" />, enabled or not. Fails when the entity is not alive.
  /// </summary>
  public bool Has<T>(Entity entity) where T : unmanaged, IComponent
    => Owner.Has<T>(_token, entity);

  /// <summary>Whether <typeparamref name="T" /> is enabled on the entity. It fails when the entity lacks it.</summary>
  public bool IsEnabled<T>(Entity entity) where T : unmanaged, IEnableableComponent
    => Owner.IsEnabled<T>(_token, entity);

  /// <summary>Borrows the World resource of type <typeparamref name="T" /> until this acquisition is disposed.</summary>
  public ref readonly T Resource<T>() where T : unmanaged
    => ref Owner.GetResource<T>(_token, AccessKind.Read);

  /// <summary>Ends the access. Disposing it again does nothing.</summary>
  public void Dispose()
    => _owner?.Release(_token);

  private World Owner => _owner ?? throw new InvalidOperationException("Scope has no owning World.");
}

// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using Roxy.Entities.Access;
using Roxy.Entities.Registration;
using Roxy.Entities.Storage;

namespace Roxy.Entities;

public sealed partial class World {
  /// <summary>
  ///   Acquires read access to entities and resources. Fails while the World is being written or changed. Dispose the
  ///   scope to end the access.
  /// </summary>
  public ReadScope Read() {
    EnsureAlive();
    return new ReadScope(this, _access.Acquire(AccessKind.Read));
  }

  /// <summary>
  ///   Acquires exclusive write access to entities and resources. Fails while any other access is active. Dispose the
  ///   scope to end the access.
  /// </summary>
  public WriteScope Write() {
    EnsureAlive();
    return new WriteScope(this, _access.Acquire(AccessKind.Write));
  }

  internal unsafe ref readonly T GetRead<T>(AccessToken token, Entity entity) where T : unmanaged, IComponent {
    var address = ResolveAddress<T>(token, entity, AccessKind.Read);
    return ref Unsafe.AsRef<T>((void*)address);
  }

  internal unsafe ref T GetWrite<T>(AccessToken token, Entity entity) where T : unmanaged, IComponent {
    var address = ResolveAddress<T>(token, entity, AccessKind.Write);
    return ref Unsafe.AsRef<T>((void*)address);
  }

  internal bool Has<T>(AccessToken token, Entity entity) where T : unmanaged, IComponent {
    var chunk = ResolveComponent<T>(token, entity, AccessKind.Read, out var component, out var _);
    return chunk.Archetype.Contains(component.Id);
  }

  internal void Release(AccessToken token)
    => _access.Release(token);

  private nint ResolveAddress<T>(AccessToken token, Entity entity, AccessKind requiredKind)
    where T : unmanaged, IComponent {
    var chunk = ResolveComponent<T>(token, entity, requiredKind, out var component, out var row);
    if (!chunk.Archetype.Contains(component.Id) ||
        !component.IsValue) {
      ThrowNoValue(chunk.Archetype, in component);
    }

    var column = chunk.Archetype.Layout.GetColumn(component.Id);
    if (requiredKind == AccessKind.Write) {
      // Handing out a mutable reference counts as a change, whether or not anything is assigned through it.
      chunk.Stamp(column, _access.VersionOf(token));
    }

    return chunk.AddressOf(column, row);
  }

  // Apart from its only caller, which is on the path of every value a scope hands out.
  [DoesNotReturn]
  private static void ThrowNoValue(Archetype archetype, in RegisteredComponent component) {
    if (archetype.IsAwaitingCleanup &&
        !archetype.Contains(component.Id)) {
      throw NotAlive();
    }

    throw component.IsBuffer
      ? RegisteredComponent.BufferUsedAsValue()
      : new InvalidOperationException("Component is absent or has no data storage.");
  }

  private ChunkDescriptor ResolveComponent<T>(AccessToken token, Entity entity, AccessKind requiredKind,
    out RegisteredComponent component, out int row) where T : unmanaged, IComponent {
    EnsureAlive();
    _access.EnsureActive(token, requiredKind);
    var location = RequireLocation(entity);
    component = _components.Resolve<T>();
    row = checked((int)location.Row);
    return _chunks.Resolve(location.ChunkId);
  }
}

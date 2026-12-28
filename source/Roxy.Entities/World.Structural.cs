// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.InteropServices;
using Roxy.Entities.Access;
using Roxy.Entities.Registration;
using Roxy.Entities.Storage;

namespace Roxy.Entities;

public sealed partial class World {
  /// <summary>Creates an entity without components. Fails while any access is active.</summary>
  public Entity Create() {
    EnsureAlive();
    var token = _access.Acquire(AccessKind.Structural);
    try {
      return CreateUnderAccess(token);
    }
    finally {
      _access.Release(token);
    }
  }

  /// <summary>Creates an empty entity under an already active structural token.</summary>
  internal Entity CreateUnderAccess(AccessToken token) {
    EnsureAlive();
    _access.EnsureActive(token, AccessKind.Structural);
    EntityReservation slot = default;
    var reserved = false;
    var commitStarted = false;
    try {
      slot = _entities.Reserve();
      reserved = true;
      using var append = _chunks.PrepareAppend(_emptyArchetype);
      commitStarted = true;
      return PublishCreation(slot, append);
    }
    finally {
      if (reserved && !commitStarted) {
        _entities.Cancel(slot);
      }
    }
  }

  /// <summary>
  ///   Destroys an entity and its components. The ones that implement <see cref="ICleanupComponent" /> stay until they are
  ///   removed; see <see cref="IsAwaitingCleanup" />. Fails when the entity is not alive or while any access is active.
  /// </summary>
  public void Destroy(Entity entity) {
    EnsureAlive();
    var token = _access.Acquire(AccessKind.Structural);
    try {
      if (!TryDestroyUnderAccess(token, entity)) {
        throw NotAlive();
      }
    }
    finally {
      _access.Release(token);
    }
  }

  /// <summary>
  ///   Adds <typeparamref name="T" /> with its data set to zero bytes, or adds a tag. Fails when the entity already has
  ///   it or while any access is active.
  /// </summary>
  public void Add<T>(Entity entity) where T : unmanaged, IComponent
    => AddCore(entity, default(T), false);

  /// <summary>
  ///   Adds <typeparamref name="T" /> with a shallow copy of <paramref name="value" />. Tags are rejected. Fails when
  ///   the entity already has the component or while any access is active.
  /// </summary>
  public void Add<T>(Entity entity, in T value) where T : unmanaged, IComponent
    => AddCore(entity, in value, true);

  /// <summary>
  ///   Removes <typeparamref name="T" /> and its data. Fails when the entity lacks it or while any access is active.
  ///   Removing the last cleanup component of an entity that was destroyed frees the entity.
  /// </summary>
  public void Remove<T>(Entity entity) where T : unmanaged, IComponent {
    EnsureAlive();
    RegisteredComponent.ThrowIfReserved<T>();
    var token = _access.Acquire(AccessKind.Structural);
    try {
      // Identity is validated before component registration, preserving the public error precedence.
      RequireLocation(entity);
      RemoveUnderAccess(token, entity, _components.Resolve<T>());
    }
    finally {
      _access.Release(token);
    }
  }

  private void AddCore<T>(Entity entity, in T value, bool supplied) where T : unmanaged, IComponent {
    EnsureAlive();
    RegisteredComponent.ThrowIfReserved<T>();
    var token = _access.Acquire(AccessKind.Structural);
    try {
      // The value may alias a World column; copy it before any storage changes.
      var snapshot = value;
      RequireLocation(entity);
      var component = _components.Resolve<T>();
      if (supplied && component.IsBuffer) {
        throw RegisteredComponent.BufferUsedAsValue();
      }

      var bytes = MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(ref snapshot, 1));
      AddUnderAccess(token, entity, component, supplied ? bytes : [], supplied);
    }
    finally {
      _access.Release(token);
    }
  }

  /// <summary>Returns false, changing nothing, for an entity that was destroyed before and awaits cleanup.</summary>
  private bool TryDestroyUnderAccess(AccessToken token, Entity entity) {
    _access.EnsureActive(token, AccessKind.Structural);
    var location = RequireLocation(entity);
    var chunk = _chunks.Resolve(location.ChunkId);
    if (!chunk.Archetype.HasCleanup) {
      Free(entity, location, chunk);
      return true;
    }

    if (chunk.Archetype.IsAwaitingCleanup) {
      return false;
    }

    KeepForCleanup(entity, location, chunk);
    return true;
  }

  // Moves an entity to the archetype of its cleanup components, instead of freeing it.
  private void KeepForCleanup(Entity entity, EntityLocation location, ChunkDescriptor source) {
    var plan = _transitions.Destroy(source.Archetype);
    using var append = _chunks.PrepareAppend(plan.Destination);
    _chunks.PrepareRemoval(source);
    CopyShared(plan, source, checked((int)location.Row), append);
    _chunks.ReleaseBuffersLeftBy(source, checked((int)location.Row), plan.Destination);
    PublishMigration(entity, location, source, append);
    _awaitingCleanupCount++;
  }

  private void Free(Entity entity, EntityLocation location, ChunkDescriptor chunk) {
    _chunks.PrepareRemoval(chunk);
    _chunks.ReleaseBuffers(chunk, checked((int)location.Row));
    var moved = chunk.RemoveAt(checked((int)location.Row));
    if (moved.WorldId != 0) {
      _entities.Move(moved.Index, moved.Generation, location with { ChunkId = chunk.Id });
    }

    _entities.Destroy(entity.Index, entity.Generation);
    _chunks.PublishRemoval(chunk);
  }

  private void RemoveUnderAccess(AccessToken token, Entity entity, RegisteredComponent component) {
    _access.EnsureActive(token, AccessKind.Structural);
    var location = RequireLocation(entity);
    var source = _chunks.Resolve(location.ChunkId);
    if (source.Archetype.IsAwaitingCleanup) {
      if (!source.Archetype.Contains(component.Id)) {
        throw NotAlive();
      }

      // The tag and the component that leaves are all it has.
      if (source.Archetype.Signature.Ids.Length == 2) {
        Free(entity, location, source);
        _awaitingCleanupCount--;
        return;
      }
    }

    var plan = _transitions.Remove(source.Archetype, component);
    using var append = _chunks.PrepareAppend(plan.Destination);
    _chunks.PrepareRemoval(source);
    CopyShared(plan, source, checked((int)location.Row), append);
    // The other buffers have moved with the copy; the row they leave is never read again.
    _chunks.ReleaseBuffer(source, checked((int)location.Row), in component);
    PublishMigration(entity, location, source, append);
  }

  private unsafe void AddUnderAccess(AccessToken token, Entity entity, RegisteredComponent component,
    ReadOnlySpan<byte> value, bool supplied) {
    _access.EnsureActive(token, AccessKind.Structural);
    var location = RequireLocation(entity);
    var source = _chunks.Resolve(location.ChunkId);
    if (source.Archetype.IsAwaitingCleanup) {
      throw NotAlive();
    }

    if (supplied && component.IsTag) {
      throw new InvalidOperationException("Tags have no data storage.");
    }

    if (value.Length != (supplied ? component.StorageSize : 0)) {
      throw new ArgumentException("Component value does not match its storage size.", nameof(value));
    }

    var plan = _transitions.Add(source.Archetype, component);
    using var append = _chunks.PrepareAppend(plan.Destination);
    _chunks.PrepareRemoval(source);
    CopyShared(plan, source, checked((int)location.Row), append);
    if (!component.IsTag) {
      var address = append.Chunk.AddressOf(plan.Destination.Layout.GetColumn(component.Id), append.Row);
      if (supplied) {
        value.CopyTo(new Span<byte>((void*)address, component.StorageSize));
      }
      else {
        NativeMemory.Clear((void*)address, (nuint)component.StorageSize);
      }
    }

    PublishMigration(entity, location, source, append);
  }

  private unsafe void SetUnderAccess(AccessToken token, Entity entity, RegisteredComponent component,
    ReadOnlySpan<byte> value) {
    _access.EnsureActive(token, AccessKind.Structural);
    var location = RequireLocation(entity);
    var chunk = _chunks.Resolve(location.ChunkId);
    if (component.IsTag ||
        !chunk.Archetype.Contains(component.Id)) {
      throw new InvalidOperationException("Component is absent or has no data storage.");
    }

    if (value.Length != component.StorageSize) {
      throw new ArgumentException("Component value does not match its storage size.", nameof(value));
    }

    // Set writes in place; it never migrates nor adds components.
    var column = chunk.Archetype.Layout.GetColumn(component.Id);
    var address = chunk.AddressOf(column, checked((int)location.Row));
    value.CopyTo(new Span<byte>((void*)address, component.StorageSize));
    chunk.Stamp(column, ChangeVersion);
  }

  private static unsafe void CopyShared(TransitionPlan plan, ChunkDescriptor source, int sourceRow,
    AppendReservation append) {
    // Strict Add/Remove changes archetype, so source and destination payloads are distinct.
    foreach (var copy in plan.Copies) {
      var from = (byte*)source.Payload.Address + copy.SourceOffset + checked(sourceRow * copy.Size);
      var to = (byte*)append.Chunk.Payload.Address + copy.DestinationOffset + checked(append.Row * copy.Size);
      Buffer.MemoryCopy(from, to, copy.Size, copy.Size);
    }

    // The payload is not cleared between uses, so every bit of the new row is written: kept or enabled.
    foreach (var (from, to) in plan.EnableCopies)
      append.Chunk.SetEnabled(to, append.Row, source.IsEnabled(from, sourceRow));

    foreach (var column in plan.EnableDefaults) append.Chunk.SetEnabled(column, append.Row, true);
  }

  private void PublishMigration(Entity entity, EntityLocation location, ChunkDescriptor source,
    AppendReservation append) {
    append.Publish(entity);
    // The entity is new to the destination chunk, which counts as a change of every component it has there.
    // The source is not stamped: the values of the entities that stay did not change.
    append.Chunk.StampAll(ChangeVersion);
    var moved = source.RemoveAt(checked((int)location.Row));
    if (moved.WorldId != 0) {
      _entities.Move(moved.Index, moved.Generation, location with { ChunkId = source.Id });
    }

    _entities.Move(entity.Index, entity.Generation, new EntityLocation(append.Chunk.Id, checked((uint)append.Row)));
    _chunks.PublishRemoval(source);
  }
}

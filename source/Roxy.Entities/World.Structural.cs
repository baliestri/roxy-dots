// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under zlib license.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Roxy.Entities.Access;
using Roxy.Entities.Storage;

namespace Roxy.Entities;

public sealed partial class World {
  public Entity Create() {
    EnsureAlive();
    var token = _access.Acquire(AccessKind.Structural);
    EntityReservation slot = default;
    var reserved = false;
    var commitStarted = false;
    try {
      slot = _entities.Reserve();
      reserved = true;
      using var append = _chunks.PrepareAppend(_emptyArchetype);
      var entity = new Entity(Id, slot.Index, slot.Generation);
      commitStarted = true;
      append.Publish(entity);
      _entities.Publish(slot, new EntityLocation(append.Chunk.Id, checked((uint)append.Row)));
      return entity;
    }
    finally {
      if (reserved && !commitStarted) {
        _entities.Cancel(slot);
      }

      _access.Release(token);
    }
  }

  public void Destroy(Entity entity) {
    EnsureAlive();
    var token = _access.Acquire(AccessKind.Structural);
    try {
      var location = RequireLocation(entity);
      var chunk = _chunks.Resolve(location.ChunkId);
      _chunks.PrepareRemoval(chunk);
      var moved = chunk.RemoveAt(checked((int)location.Row));
      if (moved.WorldId != 0) {
        _entities.Move(moved.Index, moved.Generation, new EntityLocation(chunk.Id, location.Row));
      }

      _entities.Destroy(entity.Index, entity.Generation);
      _chunks.PublishRemoval(chunk);
    }
    finally {
      _access.Release(token);
    }
  }

  public void Add<T>(Entity entity) where T : unmanaged, IComponent
    => AddCore(entity, default(T), false);

  public void Add<T>(Entity entity, in T value) where T : unmanaged, IComponent
    => AddCore(entity, in value, true);

  public void Remove<T>(Entity entity) where T : unmanaged, IComponent {
    EnsureAlive();
    var token = _access.Acquire(AccessKind.Structural);
    try {
      var location = RequireLocation(entity);
      var component = _components.Resolve<T>();
      var source = _chunks.Resolve(location.ChunkId);
      var plan = _transitions.Remove(source.Archetype, component);
      using var append = _chunks.PrepareAppend(plan.Destination);
      _chunks.PrepareRemoval(source);
      CopyShared(plan, source, checked((int)location.Row), append);
      PublishMigration(entity, location, source, append);
    }
    finally {
      _access.Release(token);
    }
  }

  private unsafe void AddCore<T>(Entity entity, in T value, bool supplied) where T : unmanaged, IComponent {
    EnsureAlive();
    var token = _access.Acquire(AccessKind.Structural);
    try {
      var snapshot = value;
      var location = RequireLocation(entity);
      var component = _components.Resolve<T>();
      if (supplied && component.IsTag) {
        throw new InvalidOperationException("Tags have no data storage.");
      }

      var source = _chunks.Resolve(location.ChunkId);
      var plan = _transitions.Add(source.Archetype, component);
      using var append = _chunks.PrepareAppend(plan.Destination);
      _chunks.PrepareRemoval(source);
      CopyShared(plan, source, checked((int)location.Row), append);
      if (!component.IsTag) {
        var address = append.Chunk.AddressOf(plan.Destination.Layout.GetColumn(component.Id), append.Row);
        if (supplied) {
          Unsafe.AsRef<T>((void*)address) = snapshot;
        }
        else {
          NativeMemory.Clear((void*)address, (nuint)component.StorageSize);
        }
      }

      PublishMigration(entity, location, source, append);
    }
    finally {
      _access.Release(token);
    }
  }

  private static unsafe void CopyShared(TransitionPlan plan, ChunkDescriptor source, int sourceRow,
    AppendReservation append) {
    // Strict Add/Remove changes archetype, so source and destination payloads are distinct.
    foreach (var copy in plan.Copies) {
      var from = (byte*)source.Payload.Address + copy.SourceOffset + checked(sourceRow * copy.Size);
      var to = (byte*)append.Chunk.Payload.Address + copy.DestinationOffset + checked(append.Row * copy.Size);
      Buffer.MemoryCopy(from, to, copy.Size, copy.Size);
    }
  }

  private void PublishMigration(Entity entity, EntityLocation location, ChunkDescriptor source,
    AppendReservation append) {
    append.Publish(entity);
    var moved = source.RemoveAt(checked((int)location.Row));
    if (moved.WorldId != 0) {
      _entities.Move(moved.Index, moved.Generation, new EntityLocation(source.Id, location.Row));
    }

    _entities.Move(entity.Index, entity.Generation, new EntityLocation(append.Chunk.Id, checked((uint)append.Row)));
    _chunks.PublishRemoval(source);
  }
}

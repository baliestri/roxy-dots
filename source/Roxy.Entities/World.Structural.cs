// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under zlib license.
// See the LICENSE file in the repository root for full license text.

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
}

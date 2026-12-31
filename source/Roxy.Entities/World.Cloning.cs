// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Access;
using Roxy.Entities.Storage;

namespace Roxy.Entities;

public sealed partial class World {
  private ClonedRows? _clonedRows;

  /// <summary>
  ///   Creates a copy of an entity: every component, buffer, tag, and enabled state, except the ones that implement
  ///   <see cref="ICleanupComponent" />. The entities that its links name are copied with it; see
  ///   <see cref="ILinkComponent" />. Returns the copy of <paramref name="source" />. When it throws, nothing was
  ///   created. Fails when the entity is not alive or while any access is active.
  /// </summary>
  /// <remarks>
  ///   Handles of the copied entities that name one of them name its copy instead, and other handles stay as they are.
  ///   The mapper of each component type finds them, the same one that snapshots use. In a type without one, they keep
  ///   naming what they named.
  /// </remarks>
  public Entity Clone(Entity source) {
    EnsureAlive();
    var token = _access.Acquire(AccessKind.Structural);
    try {
      return CloneUnderAccess(source, RequireLiving(source));
    }
    finally {
      _access.Release(token);
    }
  }

  /// <summary>
  ///   Creates <paramref name="count" /> copies of an entity as <see cref="Clone" /> does, each with its own copies of the
  ///   entities that belong to it, or none when it fails. They exist when this returns. The scope shows the copies of
  ///   <paramref name="source" /> chunk by chunk, to give them other values, and holds exclusive access to the World until
  ///   it is disposed. Fails when the entity is not alive or while any access is active.
  /// </summary>
  public BlueprintScope CloneMany(Entity source, int count) {
    EnsureAlive();
    ArgumentOutOfRangeException.ThrowIfNegative(count);
    var token = _access.Acquire(AccessKind.Structural);
    var created = false;
    try {
      var cloned = PrepareClones(source, RequireLiving(source), count);
      _createdRows.Clear();
      cloned.ListCopies(_createdRows);
      // Nothing from here on allocates or fails.
      cloned.Publish(ChangeVersion);
      created = true;
      return new BlueprintScope(this, token);
    }
    finally {
      _clonedRows?.Cancel();
      if (!created) {
        _access.Release(token);
      }
    }
  }

  private Entity CloneUnderAccess(Entity source, EntityLocation location) {
    try {
      var cloned = PrepareClones(source, location, 1);
      cloned.Publish(ChangeVersion);
      return cloned.FirstCopy;
    }
    finally {
      _clonedRows?.Cancel();
    }
  }

  private ClonedRows PrepareClones(Entity source, EntityLocation location, int count) {
    var cloned = _clonedRows ??= new ClonedRows(Id, _chunks, _entities, _components, _transitions, _reservedBuffers);
    cloned.Find(source, _chunks.Resolve(location.ChunkId), checked((int)location.Row));
    cloned.Prepare(count);
    return cloned;
  }

  private EntityLocation RequireLiving(Entity entity) {
    var location = RequireLocation(entity);
    return _chunks.Resolve(location.ChunkId).Archetype.IsAwaitingCleanup ? throw NotAlive() : location;
  }
}

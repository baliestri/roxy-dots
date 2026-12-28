// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Storage;

namespace Roxy.Entities;

public sealed partial class World {
  /// <summary>Returns the current counters of this World.</summary>
  public WorldStatistics GetStatistics() {
    EnsureAlive();
    // Every value comes from a maintained counter; nothing is enumerated or formatted here.
    var buffers = _chunks.Buffers.Usage;
    return new WorldStatistics(_entities.AliveCount - _awaitingCleanupCount, _entities.AllocatedSlotCount,
      _entities.PageCount,
      _archetypes.Count, _chunks.Count, _chunks.ActivePayloadBytes, 0, _chunks.PeakPayloadBytes, _chunks.GrowthEvents) {
      AwaitingCleanupCount = _awaitingCleanupCount,
      QueryPlanCount = _queries.Count,
      QueryBindingCount = _queries.BindingCount,
      QueryGrowthEvents = _queries.GrowthEvents,
      CommandsRecorded = RecordedCommandCount,
      CommandsExecuted = ExecutedCommandCount,
      ResourceCount = _resources.Count,
      ResourceBytes = _resources.Bytes,
      BufferBlockCount = buffers.Count,
      BufferBytes = buffers.Bytes
    };
  }

  internal void ValidateInvariants() {
    EnsureAlive();
    uint aliveSlots = 0;
    for (uint index = 0; index < _entities.AllocatedSlotCount; index++) {
      var slot = _entities.ReadSlot(index);
      if (slot.ChunkId == 0) {
        continue;
      }

      var chunk = _chunks.Resolve(slot.ChunkId);
      if (slot.Generation == 0 ||
          slot.Row >= (uint)chunk.Count ||
          chunk.ReadEntity(checked((int)slot.Row)) != new Entity(Id, index, slot.Generation)) {
        throw new InvalidOperationException("Live slot does not resolve to its entity row.");
      }

      aliveSlots++;
    }

    var active = _chunks.ActiveChunks;
    long rows = 0;
    foreach (var chunk in active) {
      ValidateChunk(chunk);
      rows += chunk.Count;
    }

    ValidateCleanup(active);
    ValidateBuffers(active);
    ValidateArchetypeChunks();
    _queries.ValidateBindings(_archetypes.Archetypes);
    if (aliveSlots != _entities.AliveCount ||
        rows != _entities.AliveCount ||
        active.Count != _chunks.Count ||
        _chunks.ActivePayloadBytes != (long)active.Count * ChunkLayout.PAYLOAD_BYTES) {
      throw new InvalidOperationException("Storage counts or payload ownership are inconsistent.");
    }
  }

  // An entity that awaits cleanup has something to clean up, and nothing else.
  private void ValidateCleanup(IReadOnlyList<ChunkDescriptor> chunks) {
    long awaiting = 0;
    foreach (var chunk in chunks) {
      if (!chunk.Archetype.IsAwaitingCleanup) {
        continue;
      }

      awaiting += chunk.Count;
      var ids = chunk.Archetype.Signature.Ids;
      var others = 0;
      foreach (var id in ids) others += _components.Resolve(id).IsCleanup ? 0 : 1;
      if (ids.Length < 2 ||
          others != 1) {
        throw new InvalidOperationException("A destroyed entity has other components than the ones to clean up.");
      }
    }

    if (awaiting != _awaitingCleanupCount) {
      throw new InvalidOperationException("The count of entities that await cleanup is wrong.");
    }
  }

  // The headers own every block outside the chunks, so what they add up to is what is in use.
  private unsafe void ValidateBuffers(IReadOnlyList<ChunkDescriptor> chunks) {
    var count = 0;
    long bytes = 0;
    foreach (var chunk in chunks) {
      foreach (var column in chunk.Archetype.Layout.BufferColumns)
        for (var row = 0; row < chunk.Count; row++) {
          var header = chunk.BufferAt(in column, row);
          var isOutside = header->Address != 0;
          if (header->Length < 0 ||
              header->Length > (isOutside ? header->OutsideCapacity : column.InlineCapacity) ||
              !isOutside && header->OutsideCapacity != 0) {
            throw new InvalidOperationException("Buffer header is inconsistent.");
          }

          count += isOutside ? 1 : 0;
          bytes += BufferMemory.BytesOf(header, column.ElementSize);
        }
    }

    if (_chunks.Buffers.Usage != (count, bytes)) {
      throw new InvalidOperationException("Buffer memory is not what the headers own.");
    }
  }

  private void ValidateChunk(ChunkDescriptor chunk) {
    _archetypes.Validate(chunk.Archetype);
    if (chunk.Count <= 0 ||
        chunk.Count > chunk.Archetype.Layout.Capacity ||
        chunk.Payload.IsDisposed ||
        chunk.ArchetypeIndex < 0 ||
        chunk.ArchetypeIndex >= chunk.Archetype.Chunks.Count ||
        !ReferenceEquals(chunk.Archetype.Chunks[chunk.ArchetypeIndex], chunk)) {
      throw new InvalidOperationException("Active chunk occupancy or ownership is inconsistent.");
    }

    var nonFull = chunk.Archetype.NonFullChunks;
    if (chunk.Count < chunk.Archetype.Layout.Capacity
          ? chunk.NonFullIndex < 0 || chunk.NonFullIndex >= nonFull.Count ||
            !ReferenceEquals(nonFull[chunk.NonFullIndex], chunk)
          : chunk.NonFullIndex != -1) {
      throw new InvalidOperationException("Chunk availability is inconsistent.");
    }

    for (var row = 0; row < chunk.Count; row++) {
      var entity = chunk.ReadEntity(row);
      if (entity.WorldId != Id ||
          !_entities.TryLocate(entity.Index, entity.Generation, out var location) ||
          location != new EntityLocation(chunk.Id, checked((uint)row))) {
        throw new InvalidOperationException("Occupied row does not resolve to its entity slot.");
      }
    }
  }

  // Every enableable type of an archetype has one bit column, inside the payload and after the entities and the
  // data, with a version slot; no other type has one.
  private void ValidateEnableColumns(Archetype archetype) {
    var layout = archetype.Layout;
    var expected = 0;
    var floor = layout.Capacity * 16;
    foreach (var column in layout.Columns)
      floor = Math.Max(floor, column.Offset + layout.Capacity * column.ElementSize);
    foreach (var id in archetype.Signature.Ids) {
      var present = layout.TryGetEnableColumn(id, out var column);
      if (present != _components.Resolve(id).IsEnableable) {
        throw new InvalidOperationException("Enableable component and bit column do not match.");
      }

      if (!present) {
        continue;
      }

      if (column.Offset != floor + expected * layout.EnableColumnBytes ||
          column.Offset + layout.EnableColumnBytes > ChunkLayout.PAYLOAD_BYTES ||
          column.VersionIndex < 0 ||
          column.VersionIndex >= layout.VersionCount) {
        throw new InvalidOperationException("Bit column is outside its place in the chunk payload.");
      }

      expected++;
    }

    if (expected != layout.EnableColumns.Length) {
      throw new InvalidOperationException("Chunk layout has a bit column without an enableable component.");
    }
  }

  private void ValidateArchetypeChunks() {
    foreach (var archetype in _archetypes.Archetypes) {
      ValidateEnableColumns(archetype);
      for (var index = 0; index < archetype.Chunks.Count; index++) {
        var chunk = archetype.Chunks[index];
        if (!ReferenceEquals(chunk.Archetype, archetype) ||
            chunk.ArchetypeIndex != index ||
            !ReferenceEquals(_chunks.Resolve(chunk.Id), chunk)) {
          throw new InvalidOperationException("Archetype references an unowned chunk.");
        }
      }

      for (var index = 0; index < archetype.NonFullChunks.Count; index++) {
        var chunk = archetype.NonFullChunks[index];
        if (!ReferenceEquals(chunk.Archetype, archetype) ||
            chunk.NonFullIndex != index ||
            chunk.Count <= 0 ||
            chunk.Count >= archetype.Layout.Capacity ||
            !ReferenceEquals(_chunks.Resolve(chunk.Id), chunk)) {
          throw new InvalidOperationException("Archetype availability list is inconsistent.");
        }
      }
    }
  }
}

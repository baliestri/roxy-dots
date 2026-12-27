// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Diagnostics;

namespace Roxy.Entities.Storage;

internal sealed partial class ChunkStore {
  private readonly List<ChunkReservation> _reservations = [];

  /// <summary>
  ///   Occupies <paramref name="count" /> rows of an archetype, first in the chunks that have room and then in new
  ///   ones, and lists them in <paramref name="rows" />. A failure occupies none. The caller has to write the rows,
  ///   their entities included, before anything else reads the store.
  /// </summary>
  internal void AppendRows(Archetype archetype, int count, List<ChunkRows> rows) {
    ObjectDisposedException.ThrowIf(_disposed, this);
    ArgumentNullException.ThrowIfNull(archetype);
    ArgumentNullException.ThrowIfNull(rows);
    ArgumentOutOfRangeException.ThrowIfNegative(count);
    if (_pendingChunk is not null) {
      throw new InvalidOperationException("Only one append may be pending in a store.");
    }

    archetype.BindChunks(this);
    rows.Clear();
    if (count == 0) {
      return;
    }

    _faults.Before(PreparationStage.TargetAppend);
    var remaining = ListRowsWithRoom(archetype, count, rows);
    if (remaining != 0) {
      ReserveChunks(archetype, remaining, rows);
    }

    // Nothing from here on allocates or fails.
    PublishReservations();
    foreach (var (chunk, _, added) in rows) {
      chunk.Count += added;
      if (chunk.Count == archetype.Layout.Capacity) {
        archetype.RemoveNonFull(chunk);
      }
    }
  }

  private static int ListRowsWithRoom(Archetype archetype, int count, List<ChunkRows> rows) {
    var remaining = count;
    for (var index = archetype.NonFullChunks.Count - 1; index >= 0 && remaining != 0; index--) {
      var chunk = archetype.NonFullChunks[index];
      var added = Math.Min(remaining, archetype.Layout.Capacity - chunk.Count);
      rows.Add(new ChunkRows(chunk, chunk.Count, added));
      remaining -= added;
    }

    return remaining;
  }

  private void ReserveChunks(Archetype archetype, int count, List<ChunkRows> rows) {
    var capacity = archetype.Layout.Capacity;
    var chunks = (count - 1) / capacity + 1;
    try {
      _faults.Before(PreparationStage.ChunkMetadata);
      _chunks.EnsureCapacity(checked(_chunks.Count + chunks));
      archetype.Chunks.EnsureCapacity(checked(archetype.Chunks.Count + chunks));
      archetype.NonFullChunks.EnsureCapacity(checked(archetype.NonFullChunks.Count + chunks));
      _reservations.EnsureCapacity(chunks);
      rows.EnsureCapacity(checked(rows.Count + chunks));
      for (var index = 0; index < chunks; index++) {
        _faults.Before(PreparationStage.NativePayload);
        // Freed IDs are taken from the end, as publishing does, and then the ones after the last.
        var id = index < _freeIds.Count
          ? _freeIds[_freeIds.Count - 1 - index]
          : checked((uint)(_chunks.Count + index - _freeIds.Count));
        var reservation = PrepareChunk(archetype, id);
        _reservations.Add(reservation);
        rows.Add(new ChunkRows(reservation.Chunk, 0, Math.Min(count - index * capacity, capacity)));
      }
    }
    catch {
      foreach (var reservation in _reservations) reservation.Dispose();
      _reservations.Clear();
      throw;
    }
  }

  private void PublishReservations() {
    foreach (var reservation in _reservations) {
      reservation.Transfer();
      var chunk = reservation.Chunk;
      if (chunk.Id == (uint)_chunks.Count) {
        _chunks.Add(chunk);
      }
      else {
        _freeIds.RemoveAt(_freeIds.Count - 1);
        _chunks[(int)chunk.Id] = chunk;
      }

      chunk.Archetype.AddChunk(chunk);
      Count++;
    }

    _reservations.Clear();
  }
}

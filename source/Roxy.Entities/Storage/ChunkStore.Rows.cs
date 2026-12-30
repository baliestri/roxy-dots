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
    ArgumentNullException.ThrowIfNull(rows);
    rows.Clear();
    var published = false;
    try {
      ReserveRows(archetype, count, rows);
      PublishRows(rows);
      published = true;
    }
    finally {
      if (!published) {
        CancelRows();
      }
    }
  }

  /// <summary>
  ///   Finds room for <paramref name="count" /> rows of an archetype, first in the chunks that have some and then in new
  ///   ones, and adds the rows to <paramref name="rows" />. They are not occupied until <see cref="PublishRows" />. Until
  ///   then other archetypes can be asked for, but not the same one again. After a failure, or to give up,
  ///   <see cref="CancelRows" /> frees the new chunks of all of them.
  /// </summary>
  internal void ReserveRows(Archetype archetype, int count, List<ChunkRows> rows) {
    ObjectDisposedException.ThrowIf(_disposed, this);
    ArgumentNullException.ThrowIfNull(archetype);
    ArgumentNullException.ThrowIfNull(rows);
    ArgumentOutOfRangeException.ThrowIfNegative(count);
    if (_pendingChunk is not null) {
      throw new InvalidOperationException("Only one append may be pending in a store.");
    }

    archetype.BindChunks(this);
    if (count == 0) {
      return;
    }

    _faults.Before(PreparationStage.TargetAppend);
    var remaining = ListRowsWithRoom(archetype, count, rows);
    if (remaining != 0) {
      ReserveChunks(archetype, remaining, rows);
    }
  }

  /// <summary>
  ///   Occupies every row reserved since the last time, which <paramref name="rows" /> lists. It allocates nothing and
  ///   does not fail.
  /// </summary>
  internal void PublishRows(List<ChunkRows> rows) {
    PublishReservations();
    foreach (var (chunk, _, added) in rows) {
      chunk.Count += added;
      if (chunk.Count == chunk.Archetype.Layout.Capacity) {
        chunk.Archetype.RemoveNonFull(chunk);
      }
    }
  }

  /// <summary>Frees the chunks reserved and not published.</summary>
  internal void CancelRows() {
    foreach (var reservation in _reservations) reservation.Dispose();
    _reservations.Clear();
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
    // Chunks of other archetypes may be reserved already.
    var reserved = _reservations.Count;
    _faults.Before(PreparationStage.ChunkMetadata);
    _chunks.EnsureCapacity(checked(_chunks.Count + reserved + chunks));
    archetype.Chunks.EnsureCapacity(checked(archetype.Chunks.Count + chunks));
    archetype.NonFullChunks.EnsureCapacity(checked(archetype.NonFullChunks.Count + chunks));
    _reservations.EnsureCapacity(checked(reserved + chunks));
    rows.EnsureCapacity(checked(rows.Count + chunks));
    for (var index = 0; index < chunks; index++) {
      _faults.Before(PreparationStage.NativePayload);
      // Freed IDs are taken from the end, as publishing does, and then the ones after the last.
      var position = reserved + index;
      var id = position < _freeIds.Count
        ? _freeIds[_freeIds.Count - 1 - position]
        : checked((uint)(_chunks.Count + position - _freeIds.Count));
      var reservation = PrepareChunk(archetype, id);
      _reservations.Add(reservation);
      rows.Add(new ChunkRows(reservation.Chunk, 0, Math.Min(count - index * capacity, capacity)));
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

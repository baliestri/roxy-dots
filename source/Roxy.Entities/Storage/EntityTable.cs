// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Diagnostics;

namespace Roxy.Entities.Storage;

internal sealed class EntityTable {
  private const int PAGE_SHIFT = 12;
  private const int PAGE_SIZE = 4096;
  private const uint PAGE_MASK = 4095;
  private const uint FREE_END = uint.MaxValue;
  private readonly PreparationFaults? _faults;
  private readonly uint _initialGeneration;

  private readonly List<EntitySlot[]> _pages = [];

  internal EntityTable(uint initialGeneration = 1, PreparationFaults? faults = null) {
    ArgumentOutOfRangeException.ThrowIfZero(initialGeneration);
    _initialGeneration = initialGeneration;
    _faults = faults;
  }

  internal uint AliveCount { get; private set; }

  internal uint AllocatedSlotCount { get; private set; }

  internal int PageCount => _pages.Count;

  internal uint FreeHead { get; private set; } = FREE_END;

  internal EntityReservation Reserve() {
    uint index;
    if (FreeHead != FREE_END) {
      index = FreeHead;
      // Recycled slots already have a page; nothing here can allocate.
      ref var recycled = ref GetSlot(index);
      FreeHead = recycled.NextFree;
    }
    else {
      if (AllocatedSlotCount == FREE_END) {
        throw new InvalidOperationException("Entity index space exhausted.");
      }

      index = AllocatedSlotCount;
      var page = checked((int)(index >> PAGE_SHIFT));
      if (page == _pages.Count) {
        _faults?.Before(PreparationStage.EntityPage);
        // Both the page and its directory entry must exist before consuming an index.
        _pages.Add(new EntitySlot[PAGE_SIZE]);
      }

      GetSlot(index).Generation = _initialGeneration;
      AllocatedSlotCount++;
    }

    ref var slot = ref GetSlot(index);
    // A reserved slot points to itself. A free-list entry can never do so;
    // live and retired slots use FREE_END, which is never an emitted index.
    slot.NextFree = index;
    return new EntityReservation(index, slot.Generation);
  }

  /// <summary>
  ///   Prepares the next <paramref name="count" /> reservations, so that none of them allocates or fails. No slot is
  ///   consumed.
  /// </summary>
  internal void EnsureReservations(int count) {
    ArgumentOutOfRangeException.ThrowIfNegative(count);
    var missing = (uint)count;
    for (var index = FreeHead; index != FREE_END && missing != 0; index = GetSlot(index).NextFree) missing--;
    if (missing == 0) {
      return;
    }

    if (missing > FREE_END - AllocatedSlotCount) {
      throw new InvalidOperationException("Entity index space exhausted.");
    }

    var pages = checked((int)(AllocatedSlotCount + missing - 1 >> PAGE_SHIFT)) + 1;
    while (_pages.Count < pages) {
      _faults?.Before(PreparationStage.EntityPage);
      _pages.Add(new EntitySlot[PAGE_SIZE]);
    }
  }

  internal void Publish(EntityReservation reservation, EntityLocation location) {
    ref var slot = ref RequireReservation(reservation);
    ValidateLocation(location);
    slot.ChunkId = location.ChunkId;
    slot.Row = location.Row;
    slot.NextFree = FREE_END;
    AliveCount++;
  }

  internal void Cancel(EntityReservation reservation) {
    ref var slot = ref RequireReservation(reservation);
    // Invalidate copies before reuse, even though no public Entity was published.
    Recycle(reservation.Index, ref slot);
  }

  internal bool TryLocate(uint index, uint generation, out EntityLocation location) {
    location = default;
    if (index >= AllocatedSlotCount ||
        generation == 0) {
      return false;
    }

    ref var slot = ref GetSlot(index);
    if (slot.ChunkId == 0 ||
        slot.Generation != generation) {
      return false;
    }

    location = new EntityLocation(slot.ChunkId, slot.Row);
    return true;
  }

  internal void Move(uint index, uint generation, EntityLocation location) {
    ref var slot = ref RequireAlive(index, generation);
    ValidateLocation(location);
    slot.ChunkId = location.ChunkId;
    slot.Row = location.Row;
  }

  internal void Destroy(uint index, uint generation) {
    ref var slot = ref RequireAlive(index, generation);
    slot.ChunkId = 0;
    slot.Row = 0;
    AliveCount--;
    Recycle(index, ref slot);
  }

  internal EntitySlot ReadSlot(uint index) {
    ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, AllocatedSlotCount);
    return GetSlot(index);
  }

  internal void RestoreTable(uint allocatedSlotCount, uint freeHead) {
    if (allocatedSlotCount == uint.MaxValue) {
      throw new InvalidDataException("Invalid entity slot count in snapshot.");
    }

    if (freeHead != FREE_END &&
        freeHead >= allocatedSlotCount) {
      throw new InvalidDataException("Invalid free-list head in snapshot.");
    }

    _pages.Clear();
    var pagesNeeded = allocatedSlotCount == 0
      ? 0
      : checked((int)((allocatedSlotCount - 1 >> PAGE_SHIFT) + 1));
    for (var page = 0; page < pagesNeeded; page++) _pages.Add(new EntitySlot[PAGE_SIZE]);

    AllocatedSlotCount = allocatedSlotCount;
    AliveCount = 0;
    FreeHead = freeHead;
  }

  internal void RestoreSlotMetadata(uint index, uint generation, uint nextFree) {
    if (index >= AllocatedSlotCount ||
        generation == 0 ||
        nextFree == index ||
        nextFree != FREE_END && nextFree >= AllocatedSlotCount) {
      throw new InvalidDataException("Invalid entity slot metadata in snapshot.");
    }

    ref var slot = ref GetSlot(index);
    slot.Generation = generation;
    slot.NextFree = nextFree;
    slot.ChunkId = 0;
    slot.Row = 0;
  }

  internal void BindRestoredEntity(uint index, uint generation, EntityLocation location) {
    ValidateLocation(location);
    if (index >= AllocatedSlotCount) {
      throw new InvalidDataException("Entity index exceeds snapshot slot table.");
    }

    ref var slot = ref GetSlot(index);
    if (slot.Generation != generation ||
        slot.ChunkId != 0 ||
        slot.NextFree != FREE_END) {
      throw new InvalidDataException("Entity slot conflicts with snapshot slot table.");
    }

    slot.ChunkId = location.ChunkId;
    slot.Row = location.Row;
    AliveCount++;
  }

  internal void ValidateRestoredTable() {
    var freeCount = 0u;
    var cursor = FreeHead;
    while (cursor != FREE_END) {
      if (freeCount >= AllocatedSlotCount) {
        throw new InvalidDataException("Cycle detected in snapshot entity free list.");
      }

      ref var slot = ref GetSlot(cursor);
      if (slot.ChunkId != 0) {
        throw new InvalidDataException("Live entity cannot appear in snapshot free list.");
      }

      cursor = slot.NextFree;
      freeCount++;
    }
  }

  private ref EntitySlot GetSlot(uint index) {
    var page = checked((int)(index >> PAGE_SHIFT));
    var row = checked((int)(index & PAGE_MASK));
    return ref _pages[page][row];
  }

  private ref EntitySlot RequireReservation(EntityReservation reservation) {
    if (reservation.Index >= AllocatedSlotCount ||
        reservation.Generation == 0) {
      throw new InvalidOperationException("Entity reservation is not active.");
    }

    ref var slot = ref GetSlot(reservation.Index);
    if (slot.Generation != reservation.Generation ||
        slot.ChunkId != 0 ||
        slot.NextFree != reservation.Index) {
      throw new InvalidOperationException("Entity reservation is not active.");
    }

    return ref slot;
  }

  private ref EntitySlot RequireAlive(uint index, uint generation) {
    if (!TryLocate(index, generation, out var _)) {
      throw new InvalidOperationException("Entity is not alive.");
    }

    return ref GetSlot(index);
  }

  private void Recycle(uint index, ref EntitySlot slot) {
    if (slot.Generation == uint.MaxValue) {
      slot.NextFree = FREE_END;
      return;
    }

    slot.Generation++;
    slot.NextFree = FreeHead;
    FreeHead = index;
  }

  private static void ValidateLocation(EntityLocation location) {
    if (location.ChunkId == 0) {
      throw new ArgumentException("A live entity requires a nonzero ChunkId.", nameof(location));
    }
  }
}

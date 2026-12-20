// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.Dispatch;

internal sealed class JobPayloadStorage<TJob> where TJob : struct {
  private readonly Lock _gate = new();
  private int _freeCount;
  private int[] _freeSlots = new int[8];
  private TJob[] _items = new TJob[8];
  private int _nextSlot;

  internal int Rent(in TJob job) {
    lock (_gate) {
      int slot;
      if (_freeCount > 0) {
        slot = _freeSlots[--_freeCount];
      }
      else {
        slot = _nextSlot++;
        if (slot == _items.Length) {
          Array.Resize(ref _items, _items.Length * 2);
        }
      }

      _items[slot] = job;
      return slot;
    }
  }

  internal ref TJob GetRef(int slot)
    => ref _items[slot];

  internal void Release(int slot) {
    lock (_gate) {
      _items[slot] = default;
      if (_freeCount == _freeSlots.Length) {
        Array.Resize(ref _freeSlots, _freeSlots.Length * 2);
      }

      _freeSlots[_freeCount++] = slot;
    }
  }
}

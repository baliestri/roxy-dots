// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.InteropServices;

namespace Roxy.Entities.Storage;

/// <summary>
///   Memory with the elements of buffers that are about to exist. It is reserved before a row or an entity is
///   published, so that running out of memory creates nothing. Only a holder of exclusive access uses it, and the list
///   is kept for the next one.
/// </summary>
internal sealed class BufferReservations {
  private readonly List<Block> _blocks = [];
  private readonly BufferMemory _memory;

  internal BufferReservations(BufferMemory memory)
    => _memory = memory;

  /// <summary>Reserves a block with a copy of <paramref name="elements" />.</summary>
  internal void Add(ReadOnlySpan<byte> elements) {
    // First the list, so that no block is lost when it cannot grow.
    _blocks.EnsureCapacity(_blocks.Count + 1);
    _blocks.Add(new Block(_memory.Reserve(elements), elements.Length));
  }

  /// <summary>The address of a block, in the order they were reserved.</summary>
  internal long AddressOf(int index)
    => _blocks[index].Address;

  /// <summary>Forgets the blocks, which belong to the headers of buffers from now on.</summary>
  internal void Commit()
    => _blocks.Clear();

  /// <summary>Frees the blocks, because the buffers will not exist.</summary>
  internal void Cancel() {
    while (_blocks.Count > 0) {
      var block = _blocks[^1];
      _blocks.RemoveAt(_blocks.Count - 1);
      _memory.Cancel(block.Address, block.Bytes);
    }
  }

  [StructLayout(LayoutKind.Auto)]
  private readonly record struct Block(long Address, int Bytes);
}

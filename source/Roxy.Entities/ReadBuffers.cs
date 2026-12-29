// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.InteropServices;

namespace Roxy.Entities;

/// <summary>
///   The buffers of one chunk, in the order of its rows, borrowed for reading until the originating query acquisition
///   ends.
/// </summary>
[StructLayout(LayoutKind.Auto)]
public readonly ref struct ReadBuffers<T> where T : unmanaged, IBufferElement {
  private readonly nint _first;
  private readonly int _rowSize;

  internal ReadBuffers(nint first, int rowSize, int count) {
    _first = first;
    _rowSize = rowSize;
    Count = count;
  }

  /// <summary>The number of rows, which is the one of the chunk.</summary>
  public int Count { get; }

  /// <summary>The buffer of a row.</summary>
  public ReadBuffer<T> this[int row] {
    get
    {
      ArgumentOutOfRangeException.ThrowIfNegative(row);
      ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, Count);
      return new ReadBuffer<T>(_first + row * _rowSize);
    }
  }
}

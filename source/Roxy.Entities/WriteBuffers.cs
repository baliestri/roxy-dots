// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Access;

namespace Roxy.Entities;

/// <summary>
///   The buffers of one chunk, in the order of its rows, borrowed for writing until the originating query acquisition
///   ends. Several threads may write the buffers of different rows.
/// </summary>
public readonly ref struct WriteBuffers<T> where T : unmanaged, IBufferElement {
  private readonly nint _first;
  private readonly int _inlineCapacity;
  private readonly World _owner;
  private readonly int _rowSize;
  private readonly AccessToken _token;

  internal WriteBuffers(World owner, AccessToken token, nint first, int rowSize, int inlineCapacity, int count) {
    _owner = owner;
    _token = token;
    _first = first;
    _rowSize = rowSize;
    _inlineCapacity = inlineCapacity;
    Count = count;
  }

  /// <summary>The number of rows, which is the one of the chunk.</summary>
  public int Count { get; }

  /// <summary>The buffer of a row.</summary>
  public WriteBuffer<T> this[int row] {
    get
    {
      ArgumentOutOfRangeException.ThrowIfNegative(row);
      ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, Count);
      return new WriteBuffer<T>(_owner, _token, _first + row * _rowSize, _inlineCapacity);
    }
  }
}

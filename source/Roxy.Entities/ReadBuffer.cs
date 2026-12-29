// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using Roxy.Entities.Storage;

namespace Roxy.Entities;

/// <summary>
///   Reads the buffer of one entity. It points to the buffer, not to a copy, and must not be used after the run or
///   scope it came from ends.
/// </summary>
public readonly unsafe ref struct ReadBuffer<T> where T : unmanaged, IBufferElement {
  internal ReadBuffer(nint header)
    => Header = (BufferHeader*)header;

  /// <summary>The number of elements.</summary>
  public int Length => Header->Length;

  /// <summary>Whether the buffer has no elements.</summary>
  public bool IsEmpty => Header->Length == 0;

  /// <summary>Borrows the element at <paramref name="index" />.</summary>
  public ref readonly T this[int index] {
    get
    {
      var header = Header;
      ArgumentOutOfRangeException.ThrowIfNegative(index);
      ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, header->Length);
      return ref ((T*)BufferMemory.ElementsOf(header))[index];
    }
  }

  /// <summary>Borrows every element, in order.</summary>
  public ReadOnlySpan<T> AsReadOnlySpan() {
    var header = Header;
    return new ReadOnlySpan<T>(BufferMemory.ElementsOf(header), header->Length);
  }

  private BufferHeader* Header {
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    get
    {
      if (field is null) {
        ThrowNoOwner();
      }

      return field;
    }
  }

  [DoesNotReturn]
  private static void ThrowNoOwner()
    => throw new InvalidOperationException("Buffer has no owning World.");
}

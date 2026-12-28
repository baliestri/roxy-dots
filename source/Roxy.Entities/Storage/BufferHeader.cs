// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.InteropServices;

namespace Roxy.Entities.Storage;

/// <summary>
///   What a row holds of a buffer, followed by the inline elements. It has the same size on every platform. Zero bytes
///   are an empty buffer, and the header has no address of itself, so a copy of the row is all it takes to move one.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct BufferHeader {
  /// <summary>The size of the header, and the alignment of a row and of the memory outside the chunk.</summary>
  internal const int BYTES = 16;

  /// <summary>The bytes of elements a row holds when no inline capacity is given.</summary>
  private const int DEFAULT_INLINE_BYTES = 128;

  /// <summary>Where the elements are when they are outside the chunk; zero while they are inline.</summary>
  internal long Address;

  internal int Length;

  /// <summary>How many elements fit outside the chunk; zero while they are inline.</summary>
  internal int OutsideCapacity;

  internal static int DefaultInlineCapacity(int elementSize)
    => DEFAULT_INLINE_BYTES / elementSize;

  /// <summary>The bytes of a row, rounded up so that every row keeps its elements aligned.</summary>
  internal static long RowSize(int elementSize, int inlineCapacity)
    => BYTES + (long)elementSize * inlineCapacity + BYTES - 1 & ~(long)(BYTES - 1);
}

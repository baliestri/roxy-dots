// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.InteropServices;
using Roxy.Entities.Storage;

namespace Roxy.Entities.Serialization;

/// <summary>
///   The rows of a saved chunk that go to one chunk of the target: <paramref name="Count" /> of them, starting at
///   <paramref name="First" />. Reading a column always consumes the rows of the whole saved chunk.
/// </summary>
[StructLayout(LayoutKind.Auto)]
internal readonly record struct SavedRows(int SavedCount, int First, int Count) {
  /// <summary>Consumes a column of the saved chunk and returns the bytes of these rows.</summary>
  internal ReadOnlySpan<byte> Take(ref SnapshotReader reader, int elementSize)
    => reader.ReadBytes(SavedCount * elementSize).Slice(First * elementSize, Count * elementSize);

  /// <summary>
  ///   Consumes a bit column of the saved chunk and copies the bits of these rows to the start of
  ///   <paramref name="destination" />, whose remaining bits must be zero and stay so.
  /// </summary>
  internal void CopyBits(ref SnapshotReader reader, Span<byte> destination) {
    var source = reader.ReadBytes(ChunkLayout.BitBytes(SavedCount))[(First >> 3)..];
    var shift = First & 7;
    var bytes = ChunkLayout.BitBytes(Count);
    if (shift == 0) {
      source[..bytes].CopyTo(destination);
    }
    else {
      for (var index = 0; index < bytes; index++) {
        var next = index + 1 < source.Length ? source[index + 1] : 0;
        destination[index] = (byte)(source[index] >> shift | next << 8 - shift);
      }
    }

    // The last byte can hold bits of rows that go to the next chunk.
    ClearBitsAfterLast(destination);
  }

  /// <summary>Sets the bits of these rows at the start of <paramref name="destination" />, with the rest as zero.</summary>
  internal void SetBits(Span<byte> destination) {
    destination[..ChunkLayout.BitBytes(Count)].Fill(byte.MaxValue);
    ClearBitsAfterLast(destination);
  }

  private void ClearBitsAfterLast(Span<byte> destination) {
    if ((Count & 7) != 0) {
      destination[Count >> 3] &= (byte)((1 << (Count & 7)) - 1);
    }
  }
}

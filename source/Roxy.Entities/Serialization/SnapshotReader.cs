// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Text;

namespace Roxy.Entities.Serialization;

[StructLayout(LayoutKind.Auto)]
internal ref struct SnapshotReader(ReadOnlySpan<byte> source) {
  private ReadOnlySpan<byte> _remaining = source;

  internal readonly int Remaining => _remaining.Length;

  internal byte ReadByte() {
    var slice = Take(1);
    return slice[0];
  }

  internal bool ReadBoolean() {
    var value = ReadByte();
    return value switch {
      0 => false,
      1 => true,
      var _ => throw new InvalidDataException("Invalid boolean byte in snapshot.")
    };
  }

  internal ushort ReadUInt16()
    => BinaryPrimitives.ReadUInt16LittleEndian(Take(sizeof(ushort)));

  internal int ReadInt32()
    => BinaryPrimitives.ReadInt32LittleEndian(Take(sizeof(int)));

  internal uint ReadUInt32()
    => BinaryPrimitives.ReadUInt32LittleEndian(Take(sizeof(uint)));

  internal ulong ReadUInt64()
    => BinaryPrimitives.ReadUInt64LittleEndian(Take(sizeof(ulong)));

  internal string ReadString() {
    var byteCount = ReadInt32();
    if (byteCount < 0) {
      throw new InvalidDataException("Negative string byte length in snapshot.");
    }

    if (byteCount == 0) {
      return string.Empty;
    }

    return Encoding.UTF8.GetString(Take(byteCount));
  }

  internal ReadOnlySpan<byte> ReadBytes(int count) {
    if (count < 0) {
      throw new InvalidDataException("Negative byte slice length in snapshot.");
    }

    return count == 0 ? ReadOnlySpan<byte>.Empty : Take(count);
  }

  private ReadOnlySpan<byte> Take(int count) {
    if ((uint)count > (uint)_remaining.Length) {
      throw new InvalidDataException("Unexpected end of snapshot data.");
    }

    var slice = _remaining[..count];
    _remaining = _remaining[count..];
    return slice;
  }
}

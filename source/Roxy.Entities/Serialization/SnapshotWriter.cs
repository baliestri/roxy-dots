// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Buffers;
using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Text;

namespace Roxy.Entities.Serialization;

[StructLayout(LayoutKind.Auto)]
internal readonly ref struct SnapshotWriter(IBufferWriter<byte> destination) {
  internal Span<byte> GetSpan(int sizeHint)
    => destination.GetSpan(sizeHint);

  internal void Advance(int count)
    => destination.Advance(count);

  internal void WriteByte(byte value) {
    var span = destination.GetSpan(1);
    span[0] = value;
    destination.Advance(1);
  }

  internal void WriteBoolean(bool value)
    => WriteByte(value ? (byte)1 : (byte)0);

  internal void WriteUInt16(ushort value) {
    var span = destination.GetSpan(sizeof(ushort));
    BinaryPrimitives.WriteUInt16LittleEndian(span, value);
    destination.Advance(sizeof(ushort));
  }

  internal void WriteInt32(int value) {
    var span = destination.GetSpan(sizeof(int));
    BinaryPrimitives.WriteInt32LittleEndian(span, value);
    destination.Advance(sizeof(int));
  }

  internal void WriteUInt32(uint value) {
    var span = destination.GetSpan(sizeof(uint));
    BinaryPrimitives.WriteUInt32LittleEndian(span, value);
    destination.Advance(sizeof(uint));
  }

  internal void WriteUInt64(ulong value) {
    var span = destination.GetSpan(sizeof(ulong));
    BinaryPrimitives.WriteUInt64LittleEndian(span, value);
    destination.Advance(sizeof(ulong));
  }

  internal void WriteString(string value) {
    var byteCount = Encoding.UTF8.GetByteCount(value.AsSpan());
    WriteInt32(byteCount);
    if (byteCount == 0) {
      return;
    }

    var span = destination.GetSpan(byteCount);
    var written = Encoding.UTF8.GetBytes(value.AsSpan(), span);
    destination.Advance(written);
  }

  internal void WriteBytes(ReadOnlySpan<byte> bytes) {
    if (bytes.IsEmpty) {
      return;
    }

    var span = destination.GetSpan(bytes.Length);
    bytes.CopyTo(span);
    destination.Advance(bytes.Length);
  }
}

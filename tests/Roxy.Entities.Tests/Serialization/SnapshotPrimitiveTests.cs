// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Buffers;
using Roxy.Entities.Serialization;

namespace Roxy.Entities.Tests.Serialization;

public sealed class SnapshotPrimitiveTests {
  [Fact]
  public void Writer_and_reader_round_trip_primitives_strings_and_bytes() {
    var buffer = new ArrayBufferWriter<byte>();
    var writer = new SnapshotWriter(buffer);

    writer.WriteByte(0xAB);
    writer.WriteBoolean(true);
    writer.WriteBoolean(false);
    writer.WriteUInt16(0x1234);
    writer.WriteInt32(-987654);
    writer.WriteUInt32(0xDEADBEEFu);
    writer.WriteUInt64(0x1122334455667788UL);
    writer.WriteString("Game.Position<float>");
    writer.WriteString(string.Empty);
    writer.WriteBytes([1, 2, 3, 4, 5]);

    var reader = new SnapshotReader(buffer.WrittenSpan);
    Assert.Equal((byte)0xAB, reader.ReadByte());
    Assert.True(reader.ReadBoolean());
    Assert.False(reader.ReadBoolean());
    Assert.Equal((ushort)0x1234, reader.ReadUInt16());
    Assert.Equal(-987654, reader.ReadInt32());
    Assert.Equal(0xDEADBEEFu, reader.ReadUInt32());
    Assert.Equal(0x1122334455667788UL, reader.ReadUInt64());
    Assert.Equal("Game.Position<float>", reader.ReadString());
    Assert.Equal(string.Empty, reader.ReadString());
    Assert.Equal([1, 2, 3, 4, 5], reader.ReadBytes(5).ToArray());
    Assert.Equal(0, reader.Remaining);
  }

  [Fact]
  public void Reader_throws_InvalidDataException_on_truncated_or_negative_length_input() {
    var buffer = new ArrayBufferWriter<byte>();
    var writer = new SnapshotWriter(buffer);
    writer.WriteInt32(-1);

    Assert.Throws<InvalidDataException>(() =>
    {
      var reader = new SnapshotReader(buffer.WrittenSpan);
      _ = reader.ReadString();
    });

    Assert.Throws<InvalidDataException>(() =>
    {
      var reader = new SnapshotReader([1, 2]);
      _ = reader.ReadInt32();
    });
  }
}

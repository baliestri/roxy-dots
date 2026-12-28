// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Buffers.Binary;
using Roxy.Entities.Registration;
using Roxy.Entities.Serialization;
using Roxy.Entities.Storage;

namespace Roxy.Entities;

// In a snapshot, a column of buffers is the length of each row, the elements of all rows one after the other, and the
// version of the column. Where the elements were, and how much room they had, is not saved.
public sealed partial class World {
  private static unsafe void WriteBufferColumn(SnapshotWriter writer, ChunkDescriptor chunk, ColumnLayout column,
    int elementSize) {
    var first = (byte*)chunk.AddressOf(column, 0);
    var lengths = writer.GetSpan(chunk.Count * sizeof(int));
    for (var row = 0; row < chunk.Count; row++)
      BinaryPrimitives.WriteInt32LittleEndian(lengths[(row * sizeof(int))..],
        ((BufferHeader*)(first + row * column.ElementSize))->Length);

    writer.Advance(chunk.Count * sizeof(int));
    for (var row = 0; row < chunk.Count; row++) {
      var header = (BufferHeader*)(first + row * column.ElementSize);
      writer.WriteBytes(new ReadOnlySpan<byte>(BufferMemory.ElementsOf(header),
        checked(header->Length * elementSize)));
    }

    writer.WriteUInt64(chunk.GetVersion(column));
  }

  private unsafe void ReadBufferColumn(ref SnapshotReader reader, ChunkDescriptor chunk, ColumnLayout column,
    in RestoredType<RegisteredComponent> restored, SavedRows rows, in SnapshotReferences references) {
    var component = restored.Target;
    var size = restored.Saved.Size;
    var elements = ReadBufferElements(ref reader, size, rows, out var lengths);
    var first = (byte*)chunk.AddressOf(column, 0);
    for (var row = 0; row < rows.Count; row++) {
      var length = lengths.ReadInt32();
      if (length == 0) {
        continue;
      }

      var header = (BufferHeader*)(first + row * column.ElementSize);
      var destination = _chunks.Buffers.Prepare(header, component.ElementSize, component.InlineCapacity, length);
      var source = elements.ReadBytes(length * size);
      if (restored.Conversion is null) {
        source.CopyTo(destination);
      }
      else {
        restored.Conversion.Convert(source, destination);
      }

      references.ApplyToValues(in component, destination, length, component.ElementSize);
      header->Length = length;
    }

    chunk.SetVersion(column.Index, reader.ReadUInt64());
  }

  /// <summary>
  ///   Consumes the lengths and the elements of a column of buffers of a saved chunk, and returns what reads those of
  ///   these rows. Every length is checked against what the snapshot still holds before anything depends on it.
  /// </summary>
  private static SnapshotReader ReadBufferElements(ref SnapshotReader reader, int elementSize, SavedRows rows,
    out SnapshotReader lengths) {
    var start = reader;
    lengths = new SnapshotReader(rows.Take(ref reader, sizeof(int)));
    var total = 0L;
    var skipped = 0L;
    for (var row = 0; row < rows.SavedCount; row++) {
      if (row == rows.First) {
        skipped = total;
      }

      var length = start.ReadInt32();
      if (length < 0) {
        throw new InvalidDataException("Negative buffer length in snapshot.");
      }

      total += (long)length * elementSize;
    }

    if (total > reader.Remaining) {
      throw new InvalidDataException("Unexpected end of snapshot data.");
    }

    return new SnapshotReader(reader.ReadBytes((int)total)[(int)skipped..]);
  }
}

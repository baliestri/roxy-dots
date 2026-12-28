// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.CompilerServices;
using Roxy.Entities.Memory;

namespace Roxy.Entities.Storage;

internal sealed class ChunkDescriptor {
  // One change version per data column, in layout order, followed by one per enableable tag. A whole chunk shares
  // them: the unit of change is the chunk and the column, never the row.
  private readonly ulong[] _versions;

  internal ChunkDescriptor(uint id, Archetype archetype, NativeBlock payload) {
    Id = id;
    Archetype = archetype;
    Payload = payload;
    _versions = new ulong[archetype.Layout.VersionCount];
  }

  internal uint Id { get; }
  internal Archetype Archetype { get; }
  internal NativeBlock Payload { get; }
  internal int Count { get; set; }
  internal int ArchetypeIndex { get; set; } = -1;
  internal int NonFullIndex { get; set; } = -1;

  internal ulong GetVersion(ColumnLayout column)
    => _versions[column.Index];

  /// <summary>Records that write access to one column of this chunk was handed out under the given version.</summary>
  internal void Stamp(ColumnLayout column, ulong version)
    => _versions[column.Index] = version;

  /// <summary>Records that an entity arrived, which counts as a change of every component it has.</summary>
  internal void StampAll(ulong version)
    => Array.Fill(_versions, version);

  /// <summary>Reads a version by its position: a data column index or the version index of a bit column.</summary>
  internal ulong GetVersion(int index)
    => _versions[index];

  internal void SetVersion(int index, ulong version)
    => _versions[index] = version;

  internal unsafe Span<byte> RawColumnBytes(ColumnLayout column, int rowCount) {
    ArgumentOutOfRangeException.ThrowIfNegative(rowCount);
    ArgumentOutOfRangeException.ThrowIfGreaterThan(rowCount, Archetype.Layout.Capacity);
    return rowCount == 0
      ? Span<byte>.Empty
      : new Span<byte>((void*)(Payload.Address + column.Offset), checked(rowCount * column.ElementSize));
  }

  internal unsafe Span<byte> RawEnableBytes(EnableColumnLayout column, int byteCount) {
    ArgumentOutOfRangeException.ThrowIfNegative(byteCount);
    ArgumentOutOfRangeException.ThrowIfGreaterThan(byteCount, Archetype.Layout.EnableColumnBytes);
    return byteCount == 0
      ? Span<byte>.Empty
      : new Span<byte>((void*)(Payload.Address + column.Offset), byteCount);
  }

  internal ulong GetVersion(EnableColumnLayout column)
    => _versions[column.VersionIndex];

  /// <summary>Records that the state of an enableable type was set in this chunk under the given version.</summary>
  internal void Stamp(EnableColumnLayout column, ulong version)
    => _versions[column.VersionIndex] = version;

  internal unsafe bool IsEnabled(EnableColumnLayout column, int row)
    => (*EnableByte(column, row) & 1 << (row & 7)) != 0;

  /// <summary>Sets the bit of a row. The row may be the one an append is about to publish.</summary>
  internal unsafe void SetEnabled(EnableColumnLayout column, int row, bool enabled) {
    var address = EnableByte(column, row);
    var bit = (byte)(1 << (row & 7));
    *address = enabled ? (byte)(*address | bit) : (byte)(*address & ~bit);
  }

  internal unsafe Entity ReadEntity(int row) {
    ArgumentOutOfRangeException.ThrowIfNegative(row);
    ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, Count);
    return Unsafe.Read<Entity>((void*)EntityAddress(row));
  }

  internal nint AddressOf(ColumnLayout column, int row) {
    ArgumentOutOfRangeException.ThrowIfNegative(row);
    ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, Archetype.Layout.Capacity);
    return Payload.Address + column.Offset + checked(row * column.ElementSize);
  }

  internal unsafe BufferHeader* BufferAt(in BufferColumnLayout column, int row)
    => (BufferHeader*)(Payload.Address + column.Offset + checked(row * column.RowSize));

  internal unsafe void WriteEntity(int row, Entity entity)
    => Unsafe.Write((void*)EntityAddress(row), entity);

  internal unsafe Entity RemoveAt(int row) {
    ReadEntity(row);
    var last = Count - 1;
    var moved = default(Entity);
    if (row != last) {
      moved = ReadEntity(last);
      foreach (var column in Archetype.Layout.Columns)
        Unsafe.CopyBlockUnaligned((void*)AddressOf(column, row), (void*)AddressOf(column, last),
          (uint)column.ElementSize);
      // The state travels with the entity that takes the freed row.
      foreach (var column in Archetype.Layout.EnableColumns) SetEnabled(column, row, IsEnabled(column, last));
      WriteEntity(row, moved);
    }

    Count--;
    return moved;
  }

  private unsafe byte* EnableByte(EnableColumnLayout column, int row) {
    ArgumentOutOfRangeException.ThrowIfNegative(row);
    ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, Archetype.Layout.Capacity);
    return (byte*)Payload.Address + column.Offset + (row >> 3);
  }

  private nint EntityAddress(int row)
    => Payload.Address + Archetype.Layout.EntityOffset + checked(row * Unsafe.SizeOf<Entity>());
}

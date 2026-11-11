// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under zlib license.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.CompilerServices;
using Roxy.Entities.Memory;

namespace Roxy.Entities.Storage;

internal sealed class ChunkDescriptor {
  // One change version per data column, in layout order. A whole chunk shares them: the unit of change is the
  // chunk and the column, never the row.
  private readonly ulong[] _versions;

  internal ChunkDescriptor(uint id, Archetype archetype, NativeBlock payload) {
    Id = id;
    Archetype = archetype;
    Payload = payload;
    _versions = new ulong[archetype.Layout.Columns.Length];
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
      WriteEntity(row, moved);
    }

    Count--;
    return moved;
  }

  private nint EntityAddress(int row)
    => Payload.Address + Archetype.Layout.EntityOffset + checked(row * Unsafe.SizeOf<Entity>());
}

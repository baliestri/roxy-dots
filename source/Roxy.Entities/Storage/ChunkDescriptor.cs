// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under zlib license.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.CompilerServices;
using Roxy.Entities.Memory;

namespace Roxy.Entities.Storage;

internal sealed class ChunkDescriptor {
  internal ChunkDescriptor(uint id, Archetype archetype, NativeBlock payload) {
    Id = id;
    Archetype = archetype;
    Payload = payload;
  }

  internal uint Id { get; }
  internal Archetype Archetype { get; }
  internal NativeBlock Payload { get; }
  internal int Count { get; set; }
  internal int ArchetypeIndex { get; set; } = -1;
  internal int NonFullIndex { get; set; } = -1;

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
    var _ = ReadEntity(row);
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

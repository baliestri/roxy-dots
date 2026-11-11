// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under zlib license.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Registration;

namespace Roxy.Entities.Storage;

internal sealed class ChunkLayout {
  internal const int PAYLOAD_BYTES = 16384;
  internal const int ALIGNMENT = 64;
  private const int ENTITY_SIZE = 16;
  private readonly ColumnLayout[] _columns;

  private ChunkLayout(int capacity, ColumnLayout[] columns) {
    Capacity = capacity;
    _columns = columns;
  }

  internal int Capacity { get; }
  internal int EntityOffset => 0;
  internal ReadOnlySpan<ColumnLayout> Columns => _columns;

  internal static ChunkLayout Create(ReadOnlySpan<RegisteredComponent> components) {
    var columnCount = 0;
    var previousId = 0;
    foreach (var component in components) {
      if (component.Id.Value <= previousId ||
          (component.IsTag ? component.StorageSize != 0 : component.StorageSize <= 0)) {
        throw new ArgumentException("Components must have increasing positive IDs and valid storage sizes.",
          nameof(components));
      }

      previousId = component.Id.Value;
      if (!component.IsTag) {
        columnCount++;
      }
    }

    var capacity = 0;
    var lower = 1;
    var upper = PAYLOAD_BYTES / ENTITY_SIZE;
    while (lower <= upper) {
      var candidate = lower + (upper - lower) / 2;
      if (Fits(components, candidate)) {
        capacity = candidate;
        lower = candidate + 1;
      }
      else {
        upper = candidate - 1;
      }
    }

    if (capacity == 0) {
      throw new InvalidOperationException("Component composition cannot fit one entity in the chunk payload.");
    }

    var columns = new ColumnLayout[columnCount];
    var columnIndex = 0;
    var cursor = checked((long)capacity * ENTITY_SIZE);
    foreach (var component in components) {
      if (component.IsTag) {
        continue;
      }

      var start = AlignUp(cursor);
      columns[columnIndex] = new ColumnLayout(component.Id, checked((int)start), component.StorageSize) {
        Index = columnIndex
      };
      columnIndex++;
      cursor = checked(start + (long)capacity * component.StorageSize);
    }

    return new ChunkLayout(capacity, columns);
  }

  internal ColumnLayout GetColumn(ComponentTypeId id)
    => TryGetColumn(id, out var column)
      ? column
      : throw new InvalidOperationException("Component has no data column in this chunk layout.");

  internal bool TryGetColumn(ComponentTypeId id, out ColumnLayout column) {
    var lower = 0;
    var upper = _columns.Length - 1;
    while (lower <= upper) {
      var middle = lower + (upper - lower) / 2;
      column = _columns[middle];
      if (column.Id == id) {
        return true;
      }

      if (column.Id.Value < id.Value) {
        lower = middle + 1;
      }
      else {
        upper = middle - 1;
      }
    }

    column = default;
    return false;
  }

  private static bool Fits(ReadOnlySpan<RegisteredComponent> components, int count) {
    var cursor = checked((long)count * ENTITY_SIZE);
    foreach (var component in components) {
      if (component.IsTag) {
        continue;
      }

      var start = AlignUp(cursor);
      cursor = checked(start + (long)count * component.StorageSize);
      if (cursor > PAYLOAD_BYTES) {
        return false;
      }
    }

    return cursor <= PAYLOAD_BYTES;
  }

  private static long AlignUp(long value)
    => checked(value + ALIGNMENT - 1 & ~(long)(ALIGNMENT - 1));
}

// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Registration;

namespace Roxy.Entities.Storage;

/// <summary>
///   Where everything sits in a chunk payload: the entities, one aligned column per component with data, and then
///   one bit column per enableable type. A composition without enableable types has no bit columns at all.
/// </summary>
internal sealed class ChunkLayout {
  internal const int PAYLOAD_BYTES = 16384;
  internal const int ALIGNMENT = 64;
  private const int ENTITY_SIZE = 16;

  /// <summary>The most rows any chunk can have: those of an entity without components.</summary>
  internal const int MAX_CAPACITY = PAYLOAD_BYTES / ENTITY_SIZE;

  private readonly BufferColumnLayout[] _bufferColumns;
  private readonly ColumnLayout[] _columns;
  private readonly EnableColumnLayout[] _enableColumns;

  private ChunkLayout(int capacity, ColumnLayout[] columns, EnableColumnLayout[] enableColumns,
    BufferColumnLayout[] bufferColumns, int versionCount) {
    Capacity = capacity;
    _columns = columns;
    _enableColumns = enableColumns;
    _bufferColumns = bufferColumns;
    VersionCount = versionCount;
  }

  internal int Capacity { get; }
  internal int EntityOffset => 0;
  internal ReadOnlySpan<ColumnLayout> Columns => _columns;
  internal ReadOnlySpan<EnableColumnLayout> EnableColumns => _enableColumns;

  /// <summary>The data columns whose rows are buffers. Empty for most archetypes.</summary>
  internal ReadOnlySpan<BufferColumnLayout> BufferColumns => _bufferColumns;

  /// <summary>One change version per data column, plus one per enableable tag, which has no data column.</summary>
  internal int VersionCount { get; }

  /// <summary>The bytes one bit column takes in a chunk of this layout.</summary>
  internal int EnableColumnBytes => BitBytes(Capacity);

  internal static ChunkLayout Create(ReadOnlySpan<RegisteredComponent> components) {
    var columnCount = 0;
    var enableCount = 0;
    var bufferCount = 0;
    var previousId = 0;
    foreach (var component in components) {
      if (component.Id.Value <= previousId ||
          (component.IsTag ? component.StorageSize != 0 : component.StorageSize <= 0)) {
        throw new ArgumentException("Components must have increasing positive IDs and valid storage sizes.",
          nameof(components));
      }

      previousId = component.Id.Value;
      columnCount += component.IsTag ? 0 : 1;
      enableCount += component.IsEnableable ? 1 : 0;
      bufferCount += component.IsBuffer ? 1 : 0;
    }

    var capacity = FindCapacity(components);
    var columns = new ColumnLayout[columnCount];
    var enableColumns = new EnableColumnLayout[enableCount];
    var bufferColumns = bufferCount == 0 ? [] : new BufferColumnLayout[bufferCount];
    var columnIndex = 0;
    var bufferIndex = 0;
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
      if (component.IsBuffer) {
        bufferColumns[bufferIndex++] = new BufferColumnLayout(component.Id, checked((int)start), component.StorageSize,
          component.ElementSize, component.InlineCapacity);
      }

      cursor = checked(start + (long)capacity * component.StorageSize);
    }

    // Bits need no alignment, so the bit columns follow the data back to back.
    var enableIndex = 0;
    var versionCount = columnCount;
    foreach (var component in components) {
      if (!component.IsEnableable) {
        continue;
      }

      var versionIndex = component.IsTag ? versionCount++ : IndexOf(columns, component.Id);
      enableColumns[enableIndex++] = new EnableColumnLayout(component.Id, checked((int)cursor), versionIndex);
      cursor += BitBytes(capacity);
    }

    return new ChunkLayout(capacity, columns, enableColumns, bufferColumns, versionCount);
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

  /// <summary>Finds the bit column of an enableable type. A composition has few of them, so this is a scan.</summary>
  internal bool TryGetEnableColumn(ComponentTypeId id, out EnableColumnLayout column) {
    foreach (var candidate in _enableColumns)
      if (candidate.Id == id) {
        column = candidate;
        return true;
      }

    column = default;
    return false;
  }

  private static int FindCapacity(ReadOnlySpan<RegisteredComponent> components) {
    var capacity = 0;
    var lower = 1;
    var upper = MAX_CAPACITY;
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

    return capacity == 0
      ? throw new InvalidOperationException("Component composition cannot fit one entity in the chunk payload.")
      : capacity;
  }

  private static bool Fits(ReadOnlySpan<RegisteredComponent> components, int count) {
    var cursor = checked((long)count * ENTITY_SIZE);
    var enableCount = 0;
    foreach (var component in components) {
      enableCount += component.IsEnableable ? 1 : 0;
      if (component.IsTag) {
        continue;
      }

      var start = AlignUp(cursor);
      cursor = checked(start + (long)count * component.StorageSize);
      if (cursor > PAYLOAD_BYTES) {
        return false;
      }
    }

    return checked(cursor + (long)enableCount * BitBytes(count)) <= PAYLOAD_BYTES;
  }

  private static int IndexOf(ColumnLayout[] columns, ComponentTypeId id) {
    foreach (var column in columns)
      if (column.Id == id) {
        return column.Index;
      }

    throw new InvalidOperationException("Enableable component has no data column in this chunk layout.");
  }

  internal static int BitBytes(int rows)
    => (rows + 7) / 8;

  private static long AlignUp(long value)
    => checked(value + ALIGNMENT - 1 & ~(long)(ALIGNMENT - 1));
}

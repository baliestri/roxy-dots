// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Runtime.CompilerServices;
using Roxy.Entities.Registration;
using Roxy.Entities.Storage;

namespace Roxy.Entities.Queries;

internal sealed class QueryArchetypeBinding {
  // The bit columns a row is checked against. All three are empty for a query without enableable terms.
  private readonly EnableColumnLayout[] _anyEnabled;

  // Where each chunk keeps the version of a filtered component.
  private readonly int[] _changed;
  private readonly QueryColumnBinding[] _columns;
  private readonly EnableColumnLayout[] _disabled;
  private readonly EnableColumnLayout[] _enabled;

  internal QueryArchetypeBinding(Archetype archetype, QueryDefinition definition) {
    Archetype = archetype;
    var layout = archetype.Layout;
    var changed = definition.Changed;
    // A change filter requires its component, so a matching archetype always has its version.
    _changed = new int[changed.Length];
    for (var index = 0; index < changed.Length; index++)
      _changed[index] = layout.TryGetColumn(changed[index], out var data)
        ? data.Index
        : layout.TryGetEnableColumn(changed[index], out var bits)
          ? bits.VersionIndex
          : throw new InvalidOperationException("Component has no change version in this chunk layout.");

    // A required component that can be disabled must be enabled in the row; an excluded one must be disabled.
    _enabled = EnableColumnsOf(layout, definition.Selector.All);
    _disabled = EnableColumnsOf(layout, definition.Selector.None);
    _anyEnabled = AnyColumnsOf(archetype, definition.Selector);
    HasRowFilter = _enabled.Length + _disabled.Length + _anyEnabled.Length != 0;

    var entries = definition.Access.Entries;
    _columns = new QueryColumnBinding[entries.Length];
    for (var index = 0; index < entries.Length; index++) {
      var entry = entries[index];
      // A required entry always has its column: the selection guarantees the component. An optional one may not.
      var present = archetype.Layout.TryGetColumn(entry.Id, out var column);
      if (!present &&
          !entry.Optional) {
        throw new InvalidOperationException("Component has no data column in this chunk layout.");
      }

      _columns[index] = new QueryColumnBinding(entry.Id, entry.Mode, column) { Present = present };
    }
  }

  internal Archetype Archetype { get; }
  internal ReadOnlySpan<QueryColumnBinding> Columns => _columns;

  /// <summary>Whether rows of this archetype have to be checked one by one. False without enableable terms.</summary>
  private bool HasRowFilter { get; }

  /// <summary>
  ///   Whether a traversal that last ran at <paramref name="since" /> should be handed this chunk: always when the
  ///   query has no change filter, otherwise when any filtered column was stamped later.
  /// </summary>
  internal bool IsChanged(ChunkDescriptor chunk, ulong since) {
    if (_changed.Length == 0) {
      return true;
    }

    foreach (var version in _changed)
      if (chunk.GetVersion(version) > since) {
        return true;
      }

    return false;
  }

  /// <summary>
  ///   Whether the query selects a row: every required component that can be disabled is enabled, every excluded
  ///   one is disabled, and the Any group has an enabled alternative.
  /// </summary>
  internal unsafe bool Matches(ChunkDescriptor chunk, int row)
    => !HasRowFilter || Matches((byte*)chunk.Payload.Address, row);

  /// <summary>
  ///   The same decision over the payload of a chunk of this archetype, without any check: the caller has
  ///   validated the access and the row.
  /// </summary>
  internal unsafe bool Matches(byte* payload, int row) {
    foreach (var column in _enabled)
      if (!IsSet(payload, column, row)) {
        return false;
      }

    foreach (var column in _disabled)
      if (IsSet(payload, column, row)) {
        return false;
      }

    if (_anyEnabled.Length == 0) {
      return true;
    }

    foreach (var column in _anyEnabled)
      if (IsSet(payload, column, row)) {
        return true;
      }

    return false;
  }

  /// <summary>
  ///   The rows of a chunk this query selects, in the cheapest form the terms allow: every row, the bits of the
  ///   one column that decides, or the terms evaluated row by row.
  /// </summary>
  internal unsafe QueryRows SelectRows(ChunkDescriptor chunk) {
    var payload = (byte*)chunk.Payload.Address;
    if (!HasRowFilter) {
      return QueryRows.Every(chunk.Count);
    }

    return _enabled.Length == 1 && _disabled.Length == 0 && _anyEnabled.Length == 0
      ? QueryRows.Bits(chunk.Count, payload + _enabled[0].Offset)
      : QueryRows.Terms(chunk.Count, payload, this);
  }

  /// <summary>How many rows of a chunk the query selects.</summary>
  internal unsafe int CountMatches(ChunkDescriptor chunk) {
    if (!HasRowFilter) {
      return chunk.Count;
    }

    var payload = (byte*)chunk.Payload.Address;
    // One column decides for most queries, and its bits are counted without looking at the rows.
    if (_enabled.Length + _disabled.Length + _anyEnabled.Length == 1) {
      return _disabled.Length == 1
        ? chunk.Count - CountBits(payload + _disabled[0].Offset, chunk.Count)
        : CountBits(payload + (_enabled.Length == 1 ? _enabled : _anyEnabled)[0].Offset, chunk.Count);
    }

    var count = 0;
    for (var row = 0; row < chunk.Count; row++) count += Matches(payload, row) ? 1 : 0;
    return count;
  }

  /// <summary>The first selected row from <paramref name="row" /> on, or the number of rows when there is none.</summary>
  internal int FindMatch(ChunkDescriptor chunk, int row) {
    while (row < chunk.Count &&
           !Matches(chunk, row)) row++;
    return row;
  }

  /// <summary>
  ///   The first row from <paramref name="row" /> on that is not selected, or the number of rows when there is none.
  /// </summary>
  internal int FindGap(ChunkDescriptor chunk, int row) {
    if (!HasRowFilter) {
      return chunk.Count;
    }

    while (row < chunk.Count &&
           Matches(chunk, row)) row++;
    return row;
  }

  /// <summary>Whether a chunk has at least one selected row; a chunk without one is not delivered.</summary>
  internal unsafe bool HasMatch(ChunkDescriptor chunk) {
    if (!HasRowFilter) {
      return true;
    }

    var payload = (byte*)chunk.Payload.Address;
    for (var row = 0; row < chunk.Count; row++)
      if (Matches(payload, row)) {
        return true;
      }

    return false;
  }

  // The bits after the last row are left over from rows that are gone.
  private static unsafe int CountBits(byte* bits, int rows) {
    var count = 0;
    var row = 0;
    for (; row + 64 <= rows; row += 64) count += BitOperations.PopCount(Unsafe.ReadUnaligned<ulong>(bits + (row >> 3)));
    for (; row + 8 <= rows; row += 8) count += BitOperations.PopCount(bits[row >> 3]);
    return row == rows ? count : count + BitOperations.PopCount(bits[row >> 3] & (1u << rows - row) - 1);
  }

  private static unsafe bool IsSet(byte* payload, EnableColumnLayout column, int row)
    => (payload[column.Offset + (row >> 3)] & 1 << (row & 7)) != 0;

  private static EnableColumnLayout[] EnableColumnsOf(ChunkLayout layout, ReadOnlySpan<ComponentTypeId> ids) {
    var columns = new List<EnableColumnLayout>();
    foreach (var id in ids)
      if (layout.TryGetEnableColumn(id, out var column)) {
        columns.Add(column);
      }

    return [.. columns];
  }

  // An alternative the archetype has and that cannot be disabled satisfies the group for every row, so nothing
  // is checked. Otherwise a row needs one of the alternatives the archetype has to be enabled.
  private static EnableColumnLayout[] AnyColumnsOf(Archetype archetype, QuerySelector selector) {
    var columns = new List<EnableColumnLayout>();
    foreach (var id in selector.Any) {
      if (!archetype.Contains(id)) {
        continue;
      }

      if (!archetype.Layout.TryGetEnableColumn(id, out var column)) {
        return [];
      }

      columns.Add(column);
    }

    return [.. columns];
  }

  /// <summary>Resolves a column through a handle. An identical plan guarantees the slot is in range.</summary>
  internal ColumnLayout GetColumn(QueryPlan plan, QueryPlan? handlePlan, int slot, QueryAccessMode declared,
    QueryAccessMode required)
    => TryGetColumn(plan, handlePlan, slot, declared, required, out var column) ? column : throw Absent();

  /// <summary>
  ///   Like <see cref="GetColumn(QueryPlan, QueryPlan, int, QueryAccessMode, QueryAccessMode)" />, returning false
  ///   when the handle is of an optional component this archetype does not have. Authorization failures throw.
  /// </summary>
  [SuppressMessage("ReSharper", "ParameterOnlyUsedForPreconditionCheck.Global",
    Justification = "Plan identity and access mode are authorization checks: a foreign or read-only handle must fail.")]
  internal bool TryGetColumn(QueryPlan plan, QueryPlan? handlePlan, int slot, QueryAccessMode declared,
    QueryAccessMode required, out ColumnLayout column) {
    if (!ReferenceEquals(plan, handlePlan)) {
      throw new InvalidOperationException("Column handle does not belong to this query.");
    }

    if (required == QueryAccessMode.Write &&
        declared != QueryAccessMode.Write) {
      throw new InvalidOperationException("Query does not authorize the requested column access.");
    }

    // Bindings hold one column per access entry, in the same canonical order as the plan.
    var binding = _columns[slot];
    column = binding.Column;
    return binding.Present;
  }

  internal ColumnLayout GetColumn(ComponentTypeId id, QueryAccessMode requiredMode)
    => TryGetColumn(id, requiredMode, out var column) ? column : throw Absent();

  /// <summary>
  ///   Like <see cref="GetColumn(ComponentTypeId, QueryAccessMode)" />, returning false when the component is
  ///   optional and this archetype does not have it. Authorization failures throw.
  /// </summary>
  internal bool TryGetColumn(ComponentTypeId id, QueryAccessMode requiredMode, out ColumnLayout column) {
    if (requiredMode is not (QueryAccessMode.Read or QueryAccessMode.Write)) {
      throw new ArgumentOutOfRangeException(nameof(requiredMode));
    }

    var lower = 0;
    var upper = _columns.Length - 1;
    while (lower <= upper) {
      var middle = lower + (upper - lower) / 2;
      var binding = _columns[middle];
      if (binding.Id == id) {
        if (binding.Mode == QueryAccessMode.Write ||
            binding.Mode == QueryAccessMode.Read && requiredMode == QueryAccessMode.Read) {
          column = binding.Column;
          return binding.Present;
        }

        break;
      }

      if (binding.Id.Value < id.Value) {
        lower = middle + 1;
      }
      else {
        upper = middle - 1;
      }
    }

    throw new InvalidOperationException("Query does not authorize the requested column access.");
  }

  private static InvalidOperationException Absent()
    => new("The optional component is absent from this chunk; use TryRead or TryWrite.");
}

// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under zlib license.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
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
  internal bool Matches(ChunkDescriptor chunk, int row) {
    if (!HasRowFilter) {
      return true;
    }

    foreach (var column in _enabled)
      if (!chunk.IsEnabled(column, row)) {
        return false;
      }

    foreach (var column in _disabled)
      if (chunk.IsEnabled(column, row)) {
        return false;
      }

    if (_anyEnabled.Length == 0) {
      return true;
    }

    foreach (var column in _anyEnabled)
      if (chunk.IsEnabled(column, row)) {
        return true;
      }

    return false;
  }

  /// <summary>Whether a chunk has at least one selected row; a chunk without one is not delivered.</summary>
  internal bool HasMatch(ChunkDescriptor chunk) {
    if (!HasRowFilter) {
      return true;
    }

    for (var row = 0; row < chunk.Count; row++)
      if (Matches(chunk, row)) {
        return true;
      }

    return false;
  }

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

// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under zlib license.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using Roxy.Entities.Registration;
using Roxy.Entities.Storage;

namespace Roxy.Entities.Queries;

internal sealed class QueryArchetypeBinding {
  private readonly ColumnLayout[] _changed;
  private readonly QueryColumnBinding[] _columns;

  internal QueryArchetypeBinding(Archetype archetype, QueryAccess access,
    ReadOnlySpan<ComponentTypeId> changed = default) {
    Archetype = archetype;
    // A change filter requires its component, so a matching archetype always has the column.
    _changed = new ColumnLayout[changed.Length];
    for (var index = 0; index < changed.Length; index++) _changed[index] = archetype.Layout.GetColumn(changed[index]);

    var entries = access.Entries;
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

  /// <summary>
  ///   Whether a traversal that last ran at <paramref name="since" /> should be handed this chunk: always when the
  ///   query has no change filter, otherwise when any filtered column was stamped later.
  /// </summary>
  internal bool IsChanged(ChunkDescriptor chunk, ulong since) {
    if (_changed.Length == 0) {
      return true;
    }

    foreach (var column in _changed)
      if (chunk.GetVersion(column) > since) {
        return true;
      }

    return false;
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

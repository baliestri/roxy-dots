// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under zlib license.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using Roxy.Entities.Registration;
using Roxy.Entities.Storage;

namespace Roxy.Entities.Queries;

internal sealed class QueryArchetypeBinding {
  private readonly QueryColumnBinding[] _columns;

  internal QueryArchetypeBinding(Archetype archetype, QueryAccess access) {
    Archetype = archetype;
    var entries = access.Entries;
    _columns = new QueryColumnBinding[entries.Length];
    for (var index = 0; index < entries.Length; index++) {
      var entry = entries[index];
      _columns[index] = new QueryColumnBinding(entry.Id, entry.Mode, archetype.Layout.GetColumn(entry.Id));
    }
  }

  internal Archetype Archetype { get; }
  internal ReadOnlySpan<QueryColumnBinding> Columns => _columns;

  /// <summary>Resolves a column through a handle. An identical plan guarantees the slot is in range.</summary>
  [SuppressMessage("ReSharper", "ParameterOnlyUsedForPreconditionCheck.Global",
    Justification = "Plan identity and access mode are authorization checks: a foreign or read-only handle must fail.")]
  internal ColumnLayout GetColumn(QueryPlan plan, QueryPlan? handlePlan, int slot, QueryAccessMode declared,
    QueryAccessMode required) {
    if (!ReferenceEquals(plan, handlePlan)) {
      throw new InvalidOperationException("Column handle does not belong to this query.");
    }

    if (required == QueryAccessMode.Write &&
        declared != QueryAccessMode.Write) {
      throw new InvalidOperationException("Query does not authorize the requested column access.");
    }

    // Bindings hold one column per access entry, in the same canonical order as the plan.
    return _columns[slot].Column;
  }

  internal ColumnLayout GetColumn(ComponentTypeId id, QueryAccessMode requiredMode) {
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
          return binding.Column;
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
}

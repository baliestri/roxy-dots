// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Registration;

namespace Roxy.Entities.Queries;

/// <summary>
///   The lookups a query declares. They are kept apart from its columns: they take no part in the selection, no
///   archetype is bound to them, and one that only reads may name a tag.
/// </summary>
internal sealed class QueryLookups {
  private readonly QueryLookupEntry[] _entries;

  private QueryLookups(QueryLookupEntry[] entries, bool hasWrites) {
    _entries = entries;
    HasWrites = hasWrites;
  }

  /// <summary>No lookup at all.</summary>
  internal static QueryLookups Nothing { get; } = new([], false);

  internal ReadOnlySpan<QueryLookupEntry> Entries => _entries;
  internal bool HasWrites { get; }

  /// <summary>
  ///   Collects the lookups of a query and refuses those whose result would depend on which rows already ran: one
  ///   that writes a component the query also uses in any other way, and one that reads a component it also writes.
  /// </summary>
  internal static QueryLookups Create(ReadOnlySpan<QueryLookupEntry> declared, QueryAccess access,
    ReadOnlySpan<ComponentTypeId> changed) {
    var entries = new List<QueryLookupEntry>(declared.Length);
    var hasWrites = false;
    foreach (var lookup in declared) {
      if (entries.Contains(lookup)) {
        continue;
      }

      foreach (var other in entries)
        if (other.Id == lookup.Id) {
          throw new ArgumentException("A component cannot have both a read and a write lookup.", nameof(declared));
        }

      var writes = lookup.Mode == QueryAccessMode.Write;
      foreach (var column in access.Entries)
        if (column.Id == lookup.Id &&
            (writes || column.Mode == QueryAccessMode.Write)) {
          throw new ArgumentException(
            "A lookup cannot share a component with a column when either of them writes it.", nameof(declared));
        }

      if (writes && changed.Contains(lookup.Id)) {
        throw new ArgumentException("A change filter cannot watch a component the query writes through a lookup.",
          nameof(declared));
      }

      hasWrites |= writes;
      entries.Add(lookup);
    }

    return new QueryLookups([.. entries], hasWrites);
  }

  /// <summary>The declared lookup of a component. A lookup that writes also authorizes reading.</summary>
  internal QueryLookupEntry Require(ComponentTypeId id, QueryAccessMode required) {
    foreach (var entry in _entries)
      if (entry.Id == id) {
        return Authorize(entry, required);
      }

    throw new InvalidOperationException("Query does not declare a lookup of the requested component.");
  }

  internal static QueryLookupEntry Authorize(QueryLookupEntry entry, QueryAccessMode required)
    => required == QueryAccessMode.Write && entry.Mode != QueryAccessMode.Write
      ? throw new InvalidOperationException("Query does not authorize writing through the requested lookup.")
      : entry;
}

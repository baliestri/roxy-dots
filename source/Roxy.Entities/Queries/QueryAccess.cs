// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.Queries;

internal sealed class QueryAccess {
  private readonly QueryAccessEntry[] _entries;

  private QueryAccess(QueryAccessEntry[] entries, bool hasWrites) {
    _entries = entries;
    HasWrites = hasWrites;
  }

  /// <summary>Access to no column.</summary>
  internal static QueryAccess Nothing { get; } = new([], false);

  internal ReadOnlySpan<QueryAccessEntry> Entries => _entries;
  internal bool HasWrites { get; }

  internal static QueryAccess Create(ComponentRegistry registry, ReadOnlySpan<QueryAccessEntry> access) {
    var entries = access.ToArray();
    var hasWrites = false;
    foreach (var entry in entries) {
      if (entry.Mode is not (QueryAccessMode.Read or QueryAccessMode.Write)) {
        throw new ArgumentOutOfRangeException(nameof(access), entry.Mode, "Unknown query access mode.");
      }

      if (registry.Resolve(entry.Id).IsTag) {
        throw new ArgumentException("Tags can only be used as query filters.", nameof(access));
      }

      hasWrites |= entry.Mode == QueryAccessMode.Write;
    }

    Array.Sort(entries, static (left, right) => left.Id.Value.CompareTo(right.Id.Value));
    var count = 0;
    foreach (var entry in entries)
      if (count != 0 &&
          entries[count - 1].Id == entry.Id) {
        if (entries[count - 1].Mode != entry.Mode) {
          throw new ArgumentException("A component cannot declare both read and write access.", nameof(access));
        }

        if (entries[count - 1].Optional != entry.Optional) {
          throw new ArgumentException("A component cannot declare both required and optional access.",
            nameof(access));
        }
      }
      else {
        entries[count++] = entry;
      }

    if (count != entries.Length) {
      Array.Resize(ref entries, count);
    }

    return new QueryAccess(entries, hasWrites);
  }
}

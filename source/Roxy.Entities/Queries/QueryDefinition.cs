// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under zlib license.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Registration;

namespace Roxy.Entities.Queries;

internal sealed class QueryDefinition {
  private QueryDefinition(ComponentRegistry components, QuerySelector selector, QueryAccess access) {
    Components = components;
    Selector = selector;
    Access = access;
  }

  internal ComponentRegistry Components { get; }
  internal QuerySelector Selector { get; }
  internal QueryAccess Access { get; }

  internal static QueryDefinition Create(ComponentRegistry registry, ReadOnlySpan<ComponentTypeId> all,
    ReadOnlySpan<ComponentTypeId> any, bool hasAny, ReadOnlySpan<ComponentTypeId> none,
    ReadOnlySpan<QueryAccessEntry> access) {
    ArgumentNullException.ThrowIfNull(registry);
    var canonicalAccess = QueryAccess.Create(registry, access);
    // Only required access takes part in the selection; an optional component may be absent.
    var required = new ComponentTypeId[checked(all.Length + canonicalAccess.Entries.Length)];
    all.CopyTo(required);
    var count = all.Length;
    foreach (var entry in canonicalAccess.Entries)
      if (!entry.Optional) {
        required[count++] = entry.Id;
      }
      else if (none.Contains(entry.Id)) {
        throw new ArgumentException("An optional component cannot be excluded.", nameof(none));
      }

    var selector = QuerySelector.Create(registry, required.AsSpan(0, count), any, hasAny, none);
    return new QueryDefinition(registry, selector, canonicalAccess);
  }
}

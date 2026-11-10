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
    var required = new ComponentTypeId[checked(all.Length + canonicalAccess.Entries.Length)];
    all.CopyTo(required);
    for (var index = 0; index < canonicalAccess.Entries.Length; index++)
      required[all.Length + index] = canonicalAccess.Entries[index].Id;

    var selector = QuerySelector.Create(registry, required, any, hasAny, none);
    return new QueryDefinition(registry, selector, canonicalAccess);
  }
}

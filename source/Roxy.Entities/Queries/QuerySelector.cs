// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under zlib license.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Registration;
using Roxy.Entities.Storage;

namespace Roxy.Entities.Queries;

internal sealed class QuerySelector {
  private readonly ComponentTypeId[] _all;
  private readonly ComponentTypeId[] _any;
  private readonly ComponentTypeId[] _none;

  private QuerySelector(ComponentTypeId[] all, ComponentTypeId[] any, bool hasAny, ComponentTypeId[] none) {
    _all = all;
    _any = any;
    HasAny = hasAny;
    _none = none;
  }

  internal ReadOnlySpan<ComponentTypeId> All => _all;
  internal ReadOnlySpan<ComponentTypeId> Any => _any;
  internal bool HasAny { get; }
  internal ReadOnlySpan<ComponentTypeId> None => _none;

  internal static QuerySelector Create(ComponentRegistry registry, ReadOnlySpan<ComponentTypeId> all,
    ReadOnlySpan<ComponentTypeId> any, bool hasAny, ReadOnlySpan<ComponentTypeId> none) {
    var canonicalAll = Canonicalize(registry, all);
    var canonicalAny = Canonicalize(registry, any);
    var canonicalNone = Canonicalize(registry, none);
    if (QueryMatcher.Intersects(canonicalAll, canonicalNone)) {
      throw new ArgumentException("Required components cannot be excluded.", nameof(none));
    }

    if (hasAny && (canonicalAny.Length == 0 || QueryMatcher.ContainsAll(canonicalNone, canonicalAny))) {
      throw new ArgumentException("Any must contain at least one component not excluded by None.", nameof(any));
    }

    return new QuerySelector(canonicalAll, canonicalAny, hasAny, canonicalNone);
  }

  private static ComponentTypeId[] Canonicalize(ComponentRegistry registry, ReadOnlySpan<ComponentTypeId> ids) {
    foreach (var id in ids) registry.Resolve(id);
    return ArchetypeSignature.Create(ids).Ids.ToArray();
  }
}

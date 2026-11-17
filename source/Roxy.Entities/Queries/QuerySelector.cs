// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Registration;
using Roxy.Entities.Storage;

namespace Roxy.Entities.Queries;

internal sealed class QuerySelector {
  private readonly ComponentTypeId[] _all;
  private readonly ComponentTypeId[] _any;
  private readonly ComponentTypeId[] _excluding;
  private readonly ComponentTypeId[] _none;

  private QuerySelector(ComponentTypeId[] all, ComponentTypeId[] any, bool hasAny, ComponentTypeId[] none,
    ComponentTypeId[] excluding) {
    _all = all;
    _any = any;
    HasAny = hasAny;
    _none = none;
    _excluding = excluding;
  }

  internal ReadOnlySpan<ComponentTypeId> All => _all;
  internal ReadOnlySpan<ComponentTypeId> Any => _any;
  internal bool HasAny { get; }
  internal ReadOnlySpan<ComponentTypeId> None => _none;

  /// <summary>
  ///   The excluded types that rule out a whole archetype. An excluded type that can be disabled does not: the
  ///   rows in which it is disabled are still selected, so its archetypes stay and each row decides.
  /// </summary>
  internal ReadOnlySpan<ComponentTypeId> Excluding => _excluding;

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

    var excluding = Array.FindAll(canonicalNone, id => !registry.Resolve(id).IsEnableable);
    return new QuerySelector(canonicalAll, canonicalAny, hasAny, canonicalNone, excluding);
  }

  private static ComponentTypeId[] Canonicalize(ComponentRegistry registry, ReadOnlySpan<ComponentTypeId> ids) {
    foreach (var id in ids) registry.Resolve(id);
    return ArchetypeSignature.Create(ids).Ids.ToArray();
  }
}

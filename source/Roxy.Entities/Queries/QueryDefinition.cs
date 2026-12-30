// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Registration;
using Roxy.Entities.Storage;

namespace Roxy.Entities.Queries;

internal sealed class QueryDefinition {
  private readonly ComponentTypeId[] _changed;

  private QueryDefinition(ComponentRegistry components, QuerySelector selector, QueryAccess access,
    QueryLookups lookups, ComponentTypeId[] changed) {
    Components = components;
    Selector = selector;
    Access = access;
    Lookups = lookups;
    _changed = changed;
    Question = access.Entries.Length + lookups.Entries.Length == 0
      ? this
      : new QueryDefinition(components, selector, QueryAccess.Nothing, QueryLookups.Nothing, changed);
  }

  internal ComponentRegistry Components { get; }
  internal QuerySelector Selector { get; }
  internal QueryAccess Access { get; }
  internal QueryLookups Lookups { get; }

  /// <summary>
  ///   What a question about the query touches while systems run together: the versions of the filtered components, and
  ///   no data. Which rows exist and which are enabled only changes through an access to the whole World.
  /// </summary>
  internal QueryDefinition Question { get; }

  /// <summary>Whether a traversal needs write access, for a column or for a lookup.</summary>
  internal bool HasWrites => Access.HasWrites || Lookups.HasWrites;

  /// <summary>
  ///   The components whose change a traversal waits for, canonical and required. Empty when the query delivers
  ///   every chunk.
  /// </summary>
  internal ReadOnlySpan<ComponentTypeId> Changed => _changed;

  internal static QueryDefinition Create(ComponentRegistry registry, ReadOnlySpan<ComponentTypeId> all,
    ReadOnlySpan<ComponentTypeId> any, bool hasAny, ReadOnlySpan<ComponentTypeId> none,
    ReadOnlySpan<QueryAccessEntry> access)
    => Create(registry, all, any, hasAny, none, access, [], []);

  internal static QueryDefinition Create(ComponentRegistry registry, ReadOnlySpan<ComponentTypeId> all,
    ReadOnlySpan<ComponentTypeId> any, bool hasAny, ReadOnlySpan<ComponentTypeId> none,
    ReadOnlySpan<QueryAccessEntry> access, ReadOnlySpan<QueryLookupEntry> lookups,
    ReadOnlySpan<ComponentTypeId> changed) {
    ArgumentNullException.ThrowIfNull(registry);
    var canonicalAccess = QueryAccess.Create(registry, access);
    foreach (var id in changed)
      // A tag that can be disabled is the exception: its state is what changes.
      if (registry.Resolve(id) is { IsTag: true, IsEnableable: false }) {
        throw new ArgumentException("Tags have no data whose change could be tracked.", nameof(changed));
      }

    var canonicalChanged = ArchetypeSignature.Create(changed).Ids.ToArray();
    // Only required access takes part in the selection; an optional component may be absent. A change filter
    // requires its component, like All.
    var required =
      new ComponentTypeId[checked(all.Length + canonicalAccess.Entries.Length + canonicalChanged.Length)];
    all.CopyTo(required);
    canonicalChanged.CopyTo(required.AsSpan(all.Length));
    var count = all.Length + canonicalChanged.Length;
    foreach (var entry in canonicalAccess.Entries)
      if (!entry.Optional) {
        required[count++] = entry.Id;
      }
      else if (none.Contains(entry.Id)) {
        throw new ArgumentException("An optional component cannot be excluded.", nameof(none));
      }

    var selector = QuerySelector.Create(registry, required.AsSpan(0, count), any, hasAny, none);
    var canonicalLookups = QueryLookups.Create(lookups, canonicalAccess, canonicalChanged);
    return new QueryDefinition(registry, selector, canonicalAccess, canonicalLookups, canonicalChanged);
  }
}

// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.InteropServices;
using Roxy.Entities.Diagnostics;
using Roxy.Entities.Queries;
using Roxy.Entities.Registration;

namespace Roxy.Entities.Storage;

internal sealed class ArchetypeRegistry {
  private readonly Dictionary<ArchetypeSignature, Archetype> _bySignature;
  private readonly ComponentRegistry _components;
  private readonly PreparationFaults? _faults;
  private readonly List<Archetype> _published = [];
  private readonly QueryRegistry? _queries;

  internal ArchetypeRegistry(ComponentRegistry components, IEqualityComparer<ArchetypeSignature>? comparer = null,
    PreparationFaults? faults = null, QueryRegistry? queries = null) {
    ArgumentNullException.ThrowIfNull(components);
    _components = components;
    _bySignature = new Dictionary<ArchetypeSignature, Archetype>(comparer);
    _faults = faults;
    _queries = queries;
    Archetypes = _published.AsReadOnly();
  }

  internal int Count => _published.Count;
  internal IReadOnlyList<Archetype> Archetypes { get; }
  internal ReadOnlySpan<Archetype> PublishedSpan => CollectionsMarshal.AsSpan(_published);

  /// <summary>The tag of the archetypes whose entities were destroyed.</summary>
  internal ComponentTypeId AwaitingCleanup => _components.AwaitingCleanup.Id;

  internal RegisteredComponent Resolve(ComponentTypeId id)
    => _components.Resolve(id);

  internal void Validate(Archetype archetype) {
    ArgumentNullException.ThrowIfNull(archetype);
    if (archetype.Id == 0 ||
        archetype.Id > (uint)_published.Count ||
        !ReferenceEquals(_published[(int)archetype.Id - 1], archetype)) {
      throw new ArgumentException("Archetype is not published in this registry.", nameof(archetype));
    }
  }

  internal Archetype GetOrCreate(ReadOnlySpan<ComponentTypeId> ids) {
    var signature = ArchetypeSignature.Create(ids);
    if (_bySignature.TryGetValue(signature, out var existing)) {
      return existing;
    }

    var components = new RegisteredComponent[signature.Ids.Length];
    for (var index = 0; index < components.Length; index++)
      components[index] = _components.Resolve(signature.Ids[index]);

    var layout = ChunkLayout.Create(components);
    var id = checked((uint)_published.Count + 1);
    var archetype = new Archetype(id, signature, layout) {
      HasCleanup = Array.Exists(components, static component => component.IsCleanup),
      HasLinks = Array.Exists(components, static component => component.IsLink),
      IsAwaitingCleanup = signature.Ids.Contains(AwaitingCleanup)
    };
    var capacity = checked(_published.Count + 1);
    var updates = _queries?.PrepareArchetype(archetype) ?? [];
    _bySignature.EnsureCapacity(capacity);
    _published.EnsureCapacity(capacity);
    _faults?.Before(PreparationStage.Archetype);
    _faults?.Before(PreparationStage.QueryPublication);

    // No growth or fallible preparation remains after the first publication.
    _bySignature.Add(signature, archetype);
    _published.Add(archetype);
    _queries?.PublishArchetype(updates);
    return archetype;
  }
}

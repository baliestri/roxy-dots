// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Access;
using Roxy.Entities.Queries;

namespace Roxy.Entities;

/// <summary>
///   Reads the buffer of any entity of the World. It takes no part in the selection of the query that declares it. An
///   entity that is not alive, belongs to another World, or lacks the buffer has none; none of them is an error.
/// </summary>
public readonly ref struct ReadBufferLookup<T> where T : unmanaged, IBufferElement {
  private readonly QueryLookupEntry _entry;
  private readonly World? _owner;
  private readonly AccessToken _token;

  internal ReadBufferLookup(World owner, AccessToken token, QueryLookupEntry entry) {
    _owner = owner;
    _token = token;
    _entry = entry;
  }

  /// <summary>Whether the entity has the buffer, even an empty one.</summary>
  public bool Has(Entity entity)
    => RequireOwner().LookupHas(_token, _entry, entity);

  /// <summary>
  ///   Finds the buffer of <paramref name="entity" />. Returns false when it has none, and <paramref name="buffer" />
  ///   must then not be used.
  /// </summary>
  public bool TryFind(Entity entity, out ReadBuffer<T> buffer) {
    var address = RequireOwner().LookupRead(_token, _entry, entity);
    buffer = new ReadBuffer<T>(address);
    return address != 0;
  }

  private World RequireOwner()
    => _owner ?? throw new InvalidOperationException("Lookup has no owning World.");
}

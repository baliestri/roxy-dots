// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.CompilerServices;
using Roxy.Entities.Access;
using Roxy.Entities.Queries;

namespace Roxy.Entities;

/// <summary>
///   Reads <typeparamref name="T" /> of any entity of the World. As a parameter of <c>Execute</c> it declares that
///   access and takes no part in the selection. An entity that is not alive, belongs to another World, lacks the
///   component, or has it disabled has no value; none of them is an error.
/// </summary>
public readonly ref struct ReadLookup<T> where T : unmanaged, IComponent {
  private readonly QueryLookupEntry _entry;
  private readonly World? _owner;
  private readonly AccessToken _token;

  internal ReadLookup(World owner, AccessToken token, QueryLookupEntry entry) {
    _owner = owner;
    _token = token;
    _entry = entry;
  }

  /// <summary>Whether the entity has <typeparamref name="T" />, enabled if it can be disabled. Accepts tags.</summary>
  public bool Has(Entity entity)
    => RequireOwner().LookupHas(_token, _entry, entity);

  /// <summary>
  ///   Borrows the component of <paramref name="entity" />, not a copy, or nothing when it has none. The reference
  ///   must not be used after the run or scope ends. Fails for a tag.
  /// </summary>
  public unsafe OptionalRead<T> Find(Entity entity) {
    var address = RequireOwner().LookupRead(_token, _entry, entity);
    return address == 0 ? default : new OptionalRead<T>(in Unsafe.AsRef<T>((void*)address));
  }

  private World RequireOwner()
    => _owner ?? throw new InvalidOperationException("Lookup has no owning World.");
}

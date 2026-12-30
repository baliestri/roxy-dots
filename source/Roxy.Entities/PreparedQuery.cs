// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Access;
using Roxy.Entities.Dispatch;
using Roxy.Entities.Queries;
using Roxy.Entities.Registration;

namespace Roxy.Entities;

/// <summary>A prepared selection and its permissions, owned by its World.</summary>
public sealed partial class PreparedQuery {
  // What a parallel traversal of this prepared query reuses from one run to the next. It holds nothing until
  // the first one.
  private readonly ChunkDispatch _dispatch = new();
  private readonly World _owner;

  internal PreparedQuery(World owner, QueryPlan plan) {
    _owner = owner;
    Plan = plan;
  }

  internal QueryPlan Plan { get; }

  /// <summary>
  ///   The World version at the last traversal of this prepared query, which a change filter compares with. It belongs to
  ///   the prepared query, not to the plan, so every runner and every query a caller prepares has a memory of its own.
  /// </summary>
  internal ulong LastTraversal { get; private set; }

  internal bool BelongsTo(World world)
    => ReferenceEquals(_owner, world);

  /// <summary>Resolves a declared data column once. Fails when <typeparamref name="T" /> has no declared access.</summary>
  public QueryColumn<T> Column<T>() where T : unmanaged, IComponent {
    var slot = FindSlot(_owner.ResolveUnbuffered<T>().Id);
    return new QueryColumn<T>(Plan, slot, Plan.Definition.Access.Entries[slot].Mode);
  }

  /// <summary>Resolves the declared buffers once. Fails when <typeparamref name="T" /> has no declared access.</summary>
  public QueryBuffers<T> Buffers<T>() where T : unmanaged, IBufferElement {
    var component = _owner.ResolveQueryComponent<T>();
    var slot = FindSlot(component.Id);
    return new QueryBuffers<T>(Plan, slot, Plan.Definition.Access.Entries[slot].Mode, component.InlineCapacity);
  }

  /// <summary>Resolves a declared lookup once. Fails when <typeparamref name="T" /> has no declared lookup.</summary>
  public QueryLookup<T> Lookup<T>() where T : unmanaged, IComponent
    => new(Plan, Plan.Definition.Lookups.Require(_owner.ResolveUnbuffered<T>().Id, QueryAccessMode.Read));

  /// <summary>
  ///   Resolves a declared lookup of a buffer once. Fails when <typeparamref name="T" /> has no declared lookup.
  /// </summary>
  public QueryBufferLookup<T> BufferLookup<T>() where T : unmanaged, IBufferElement
    => new(Plan, Plan.Definition.Lookups.Require(_owner.ResolveQueryComponent<T>().Id, QueryAccessMode.Read));

  /// <summary>
  ///   Acquires read access and starts a traversal. Fails when the query declares writes or the access conflicts with
  ///   an active one. Dispose the scope to end the access.
  /// </summary>
  public QueryReadScope Read() {
    var token = _owner.AcquireQuery(Plan, AccessKind.Read);
    return new QueryReadScope(_owner, Plan, token, Remember(token), _dispatch);
  }

  /// <summary>
  ///   Acquires write access and starts a traversal. Fails when the access conflicts with an active one. Dispose the
  ///   scope to end the access.
  /// </summary>
  public QueryWriteScope Write() {
    var token = _owner.AcquireQuery(Plan, AccessKind.Write);
    return new QueryWriteScope(_owner, Plan, token, Remember(token), _dispatch);
  }

  private int FindSlot(ComponentTypeId id) {
    var entries = Plan.Definition.Access.Entries;
    for (var slot = 0; slot < entries.Length; slot++)
      if (entries[slot].Id == id) {
        return slot;
      }

    throw new InvalidOperationException("Query does not declare access to the requested component.");
  }

  // Called once access is held, or once a structural change of what the query selects cannot fail anymore, which counts
  // as a traversal. The traversal that begins now filters against the previous one, and from here on
  // this one is the previous: what it writes itself carries the version it remembers, which is the version of its
  // own acquisition, so it will not see it again, and a traversal cut short by an exception still counts.
  internal ulong Remember(AccessToken token) {
    var since = LastTraversal;
    LastTraversal = _owner.VersionOf(token);
    return since;
  }
}

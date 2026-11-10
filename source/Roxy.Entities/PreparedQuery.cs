// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under zlib license.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Access;
using Roxy.Entities.Queries;

namespace Roxy.Entities;

/// <summary>A prepared selection and its permissions, owned by its World.</summary>
public sealed class PreparedQuery {
  private readonly World _owner;
  private readonly QueryPlan _plan;

  internal PreparedQuery(World owner, QueryPlan plan) {
    _owner = owner;
    _plan = plan;
  }

  /// <summary>Resolves a declared data column once. Fails when <typeparamref name="T" /> has no declared access.</summary>
  public QueryColumn<T> Column<T>() where T : unmanaged, IComponent {
    var component = _owner.ResolveQueryComponent<T>();
    var entries = _plan.Definition.Access.Entries;
    for (var slot = 0; slot < entries.Length; slot++)
      if (entries[slot].Id == component.Id) {
        return new QueryColumn<T>(_plan, slot, entries[slot].Mode);
      }

    throw new InvalidOperationException("Query does not declare access to the requested component.");
  }

  public QueryReadScope Read()
    => new(_owner, _plan, _owner.AcquireQuery(_plan, AccessKind.Read));

  public QueryWriteScope Write()
    => new(_owner, _plan, _owner.AcquireQuery(_plan, AccessKind.Write));
}

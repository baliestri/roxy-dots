// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.InteropServices;
using Roxy.Entities.Queries;
using Roxy.Entities.Registration;

namespace Roxy.Entities;

/// <summary>A mutable, World-bound query description. Preparation creates an independent snapshot.</summary>
public sealed class QueryBuilder {
  private readonly List<QueryAccessEntry> _access = [];
  private readonly List<ComponentTypeId> _all = [];
  private readonly List<ComponentTypeId> _any = [];
  private readonly List<ComponentTypeId> _changed = [];
  private readonly ComponentRegistry _components;
  private readonly List<QueryLookupEntry> _lookups = [];
  private readonly List<ComponentTypeId> _none = [];
  private readonly World _owner;
  private bool _hasAny;

  internal QueryBuilder(World owner, ComponentRegistry components) {
    _owner = owner;
    _components = components;
  }

  /// <summary>Requires <typeparamref name="T" /> without giving access to its data. Tags are accepted.</summary>
  public QueryBuilder All<T>() where T : unmanaged, IComponent {
    _all.Add(_owner.ResolveQueryComponent<T>().Id);
    return this;
  }

  /// <summary>Declares the Any group without clearing its existing alternatives.</summary>
  public QueryBuilder Any() {
    _owner.EnsureQueryAlive();
    _hasAny = true;
    return this;
  }

  /// <summary>
  ///   Adds <typeparamref name="T" /> to the Any group. An entity needs at least one component of the group.
  /// </summary>
  public QueryBuilder Any<T>() where T : unmanaged, IComponent {
    var component = _owner.ResolveQueryComponent<T>();
    _any.Add(component.Id);
    _hasAny = true;
    return this;
  }

  /// <summary>
  ///   Excludes entities that have <typeparamref name="T" />. One that can be disabled excludes only while enabled.
  /// </summary>
  public QueryBuilder None<T>() where T : unmanaged, IComponent {
    _none.Add(_owner.ResolveQueryComponent<T>().Id);
    return this;
  }

  /// <summary>Requires <typeparamref name="T" /> and authorizes reading it. Tags are rejected.</summary>
  public QueryBuilder Read<T>() where T : unmanaged, IComponent {
    var component = _owner.ResolveQueryComponent<T>();
    if (component.IsTag) {
      throw new InvalidOperationException("Tags have no data storage.");
    }

    _access.Add(new QueryAccessEntry(component.Id, QueryAccessMode.Read));
    return this;
  }

  /// <summary>
  ///   Requires <typeparamref name="T" /> and authorizes writing it, so the query needs write access. Tags are
  ///   rejected.
  /// </summary>
  public QueryBuilder Write<T>() where T : unmanaged, IComponent {
    var component = _owner.ResolveQueryComponent<T>();
    if (component.IsTag) {
      throw new InvalidOperationException("Tags have no data storage.");
    }

    _access.Add(new QueryAccessEntry(component.Id, QueryAccessMode.Write));
    return this;
  }

  /// <summary>
  ///   Authorizes reading <typeparamref name="T" /> without requiring it: entities with and without the component
  ///   are selected, and each chunk tells whether it has the column.
  /// </summary>
  public QueryBuilder OptionalRead<T>() where T : unmanaged, IComponent
    => Optional<T>(QueryAccessMode.Read);

  /// <summary>
  ///   Authorizes writing <typeparamref name="T" /> without requiring it. Like <see cref="Write{T}" />, it makes the
  ///   query need write access.
  /// </summary>
  public QueryBuilder OptionalWrite<T>() where T : unmanaged, IComponent
    => Optional<T>(QueryAccessMode.Write);

  private QueryBuilder Optional<T>(QueryAccessMode mode) where T : unmanaged, IComponent {
    var component = _owner.ResolveUnbuffered<T>();
    if (component.IsTag) {
      throw new InvalidOperationException("Tags have no data storage.");
    }

    _access.Add(new QueryAccessEntry(component.Id, mode) { Optional = true });
    return this;
  }

  /// <summary>
  ///   Authorizes reading <typeparamref name="T" /> of any entity through the lookup each chunk hands out. The
  ///   selection does not change. Tags are accepted. <see cref="Prepare" /> fails when the query also writes
  ///   <typeparamref name="T" />.
  /// </summary>
  public QueryBuilder ReadLookup<T>() where T : unmanaged, IComponent
    => Lookup(_owner.ResolveQueryComponent<T>(), QueryAccessMode.Read);

  /// <summary>
  ///   Authorizes writing <typeparamref name="T" /> of any entity through the lookup each chunk hands out, so the
  ///   query needs write access and cannot be traversed in parallel. The selection does not change. Tags are
  ///   rejected. <see cref="Prepare" /> fails when the query also uses <typeparamref name="T" /> as a column, in a
  ///   change filter, or in a lookup that reads.
  /// </summary>
  public QueryBuilder WriteLookup<T>() where T : unmanaged, IComponent {
    var component = _owner.ResolveQueryComponent<T>();
    if (component.IsTag) {
      throw new InvalidOperationException("Tags have no data storage.");
    }

    return Lookup(component, QueryAccessMode.Write);
  }

  private QueryBuilder Lookup(RegisteredComponent component, QueryAccessMode mode) {
    _lookups.Add(new QueryLookupEntry(component.Id, mode) {
      IsTag = component.IsTag,
      IsEnableable = component.IsEnableable,
      InlineCapacity = component.InlineCapacity
    });
    return this;
  }

  /// <summary>
  ///   Requires <typeparamref name="T" /> and delivers only the chunks in which it was written since the previous
  ///   traversal of the prepared query. With several filters, one changed component is enough. Asking for write
  ///   access counts as a change, and the first traversal sees everything.
  /// </summary>
  public QueryBuilder Changed<T>() where T : unmanaged, IComponent {
    var component = _owner.ResolveQueryComponent<T>();
    // A tag that can be disabled is accepted: enabling and disabling it is its change.
    if (component is { IsTag: true, IsEnableable: false }) {
      throw new InvalidOperationException("Tags have no data storage.");
    }

    _changed.Add(component.Id);
    return this;
  }

  /// <summary>
  ///   Creates a reusable query from the current description. Later changes to this builder do not affect it.
  /// </summary>
  public PreparedQuery Prepare() {
    _owner.EnsureQueryAlive();
    var definition = QueryDefinition.Create(_components, CollectionsMarshal.AsSpan(_all),
      CollectionsMarshal.AsSpan(_any), _hasAny, CollectionsMarshal.AsSpan(_none), CollectionsMarshal.AsSpan(_access),
      CollectionsMarshal.AsSpan(_lookups), CollectionsMarshal.AsSpan(_changed));
    return new PreparedQuery(_owner, _owner.PrepareQuery(definition));
  }
}

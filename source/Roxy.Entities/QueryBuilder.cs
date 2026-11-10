// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under zlib license.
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
  private readonly ComponentRegistry _components;
  private readonly List<ComponentTypeId> _none = [];
  private readonly World _owner;
  private bool _hasAny;

  internal QueryBuilder(World owner, ComponentRegistry components) {
    _owner = owner;
    _components = components;
  }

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

  public QueryBuilder Any<T>() where T : unmanaged, IComponent {
    var component = _owner.ResolveQueryComponent<T>();
    _any.Add(component.Id);
    _hasAny = true;
    return this;
  }

  public QueryBuilder None<T>() where T : unmanaged, IComponent {
    _none.Add(_owner.ResolveQueryComponent<T>().Id);
    return this;
  }

  public QueryBuilder Read<T>() where T : unmanaged, IComponent {
    var component = _owner.ResolveQueryComponent<T>();
    if (component.IsTag) {
      throw new InvalidOperationException("Tags have no data storage.");
    }

    _access.Add(new QueryAccessEntry(component.Id, QueryAccessMode.Read));
    return this;
  }

  public QueryBuilder Write<T>() where T : unmanaged, IComponent {
    var component = _owner.ResolveQueryComponent<T>();
    if (component.IsTag) {
      throw new InvalidOperationException("Tags have no data storage.");
    }

    _access.Add(new QueryAccessEntry(component.Id, QueryAccessMode.Write));
    return this;
  }

  public PreparedQuery Prepare() {
    _owner.EnsureQueryAlive();
    var definition = QueryDefinition.Create(_components, CollectionsMarshal.AsSpan(_all),
      CollectionsMarshal.AsSpan(_any), _hasAny, CollectionsMarshal.AsSpan(_none), CollectionsMarshal.AsSpan(_access));
    return new PreparedQuery(_owner, _owner.PrepareQuery(definition));
  }
}

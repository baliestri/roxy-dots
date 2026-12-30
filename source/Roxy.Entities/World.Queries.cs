// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Access;
using Roxy.Entities.Queries;
using Roxy.Entities.Registration;

namespace Roxy.Entities;

public sealed partial class World {
  /// <summary>Starts the description of a query over this World.</summary>
  public QueryBuilder Query() {
    EnsureAlive();
    return new QueryBuilder(this, _components);
  }

  internal void EnsureQueryAlive()
    => EnsureAlive();

  internal RegisteredComponent ResolveQueryComponent<T>() where T : unmanaged, IComponent {
    EnsureAlive();
    return _components.Resolve<T>();
  }

  /// <summary>
  ///   Like <see cref="ResolveQueryComponent{T}" />, for a member that would treat a row as one value of
  ///   <typeparamref name="T" />, which a buffer is not. What a tag cannot do is left to the caller.
  /// </summary>
  internal RegisteredComponent ResolveUnbuffered<T>() where T : unmanaged, IComponent {
    var component = ResolveQueryComponent<T>();
    return component.IsBuffer ? throw RegisteredComponent.BufferUsedAsValue() : component;
  }

  internal AccessToken AcquireQuery(QueryPlan plan, AccessKind kind) {
    EnsureAlive();
    ValidateQueryPlan(plan, kind);
    return _access.Acquire(kind, plan.Definition);
  }

  /// <summary>
  ///   Acquires read access for a question about a query, which may declare writes: no component is handed out.
  /// </summary>
  internal AccessToken AcquireQuestion(QueryPlan plan) {
    EnsureAlive();
    _queries.Validate(plan);
    return _access.Acquire(AccessKind.Read, plan.Definition.Question);
  }

  /// <summary>
  ///   Opens a batch: until it is disposed, acquisitions that do not conflict may be held at the same time and
  ///   from several threads, and structural changes are refused. Requires no active access.
  /// </summary>
  internal AccessBatch OpenBatch(int slots) {
    EnsureAlive();
    return new AccessBatch(_access, _access.OpenBatch(slots));
  }

  internal void ValidateQueryAccess(QueryPlan plan, AccessToken token, AccessKind kind) {
    EnsureAlive();
    ValidateQueryPlan(plan, kind);
    _access.EnsureActive(token, kind);
  }

  private void ValidateQueryPlan(QueryPlan plan, AccessKind kind) {
    if (kind is not (AccessKind.Read or AccessKind.Write)) {
      throw new ArgumentOutOfRangeException(nameof(kind), kind, "Queries require Read or Write access.");
    }

    _queries.Validate(plan);
    if (kind == AccessKind.Read &&
        plan.Definition.HasWrites) {
      throw new InvalidOperationException("A query declaring writes cannot acquire Read access.");
    }
  }

  internal QueryPlan PrepareQuery(QueryDefinition definition) {
    EnsureAlive();
    var token = _access.Acquire(AccessKind.Structural);
    try {
      return _queries.Prepare(definition, _archetypes.Archetypes);
    }
    finally {
      _access.Release(token);
    }
  }
}

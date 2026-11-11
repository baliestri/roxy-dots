// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under zlib license.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Access;
using Roxy.Entities.Queries;

namespace Roxy.Entities;

/// <summary>A read acquisition. Copies and enumerators share its generational lifetime.</summary>
public readonly ref struct QueryReadScope {
  private readonly World? _owner;
  private readonly QueryPlan? _plan;
  private readonly ulong _since;
  private readonly AccessToken _token;

  internal QueryReadScope(World owner, QueryPlan plan, AccessToken token, ulong since = 0) {
    _owner = owner;
    _plan = plan;
    _token = token;
    _since = since;
  }

  public Enumerator GetEnumerator() {
    var owner = Owner;
    owner.ValidateQueryAccess(_plan!, _token, AccessKind.Read);
    return new Enumerator(owner, _plan!, _token, _since);
  }

  /// <summary>Borrows the World resource of type <typeparamref name="T" /> until this acquisition is disposed.</summary>
  public ref readonly T Resource<T>() where T : unmanaged
    => ref Owner.GetResource<T>(_token, AccessKind.Read);

  public void Dispose()
    => _owner?.Release(_token);

  private World Owner => _owner ?? throw new InvalidOperationException("Scope has no owning World.");

  public ref struct Enumerator {
    private QueryCursor _cursor;
    private readonly World? _owner;
    private readonly QueryPlan? _plan;
    private readonly AccessToken _token;

    internal Enumerator(World owner, QueryPlan plan, AccessToken token, ulong since) {
      _owner = owner;
      _plan = plan;
      _token = token;
      _cursor = new QueryCursor(plan, since);
    }

    public QueryReadChunk Current {
      get
      {
        var owner = Owner;
        owner.ValidateQueryAccess(_plan!, _token, AccessKind.Read);
        return new QueryReadChunk(owner, _plan!, _token, _cursor.CurrentBinding, _cursor.CurrentChunk);
      }
    }

    public bool MoveNext() {
      Owner.ValidateQueryAccess(_plan!, _token, AccessKind.Read);
      return _cursor.MoveNext();
    }

    private readonly World Owner => _owner ?? throw new InvalidOperationException("Enumerator has no owning World.");
  }
}

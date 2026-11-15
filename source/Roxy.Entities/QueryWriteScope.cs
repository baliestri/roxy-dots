// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under zlib license.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Access;
using Roxy.Entities.Dispatch;
using Roxy.Entities.Queries;

namespace Roxy.Entities;

/// <summary>An exclusive write acquisition. Copies and enumerators share its generational lifetime.</summary>
public readonly ref struct QueryWriteScope {
  private readonly ChunkDispatch? _dispatch;
  private readonly World? _owner;
  private readonly QueryPlan? _plan;
  private readonly ulong _since;
  private readonly AccessToken _token;

  internal QueryWriteScope(World owner, QueryPlan plan, AccessToken token, ulong since = 0,
    ChunkDispatch? dispatch = null) {
    _owner = owner;
    _plan = plan;
    _token = token;
    _since = since;
    _dispatch = dispatch;
  }

  /// <summary>
  ///   Runs <paramref name="work" /> once on every chunk this query selects, on the calling thread and on the
  ///   workers the runtime was lent, and returns when all of them finished. The order of the chunks and the
  ///   thread of each one are unspecified. Without workers, or with fewer than two chunks, everything runs on
  ///   the calling thread. If the work throws, the other threads finish the chunk they are on and stop, and the
  ///   exception of the earliest failed chunk is thrown here; what was already written stays written.
  /// </summary>
  public void ForEachParallel(IWriteChunkWork work) {
    ArgumentNullException.ThrowIfNull(work);
    var owner = Owner;
    owner.ValidateQueryAccess(_plan!, _token, AccessKind.Write);
    (_dispatch ?? new ChunkDispatch()).Run(owner, _plan!, _token, _since, null, work);
  }

  public Enumerator GetEnumerator() {
    var owner = Owner;
    owner.ValidateQueryAccess(_plan!, _token, AccessKind.Write);
    return new Enumerator(owner, _plan!, _token, _since);
  }

  /// <summary>
  ///   Borrows the mutable World resource of type <typeparamref name="T" /> until this acquisition is disposed.
  /// </summary>
  public ref T Resource<T>() where T : unmanaged
    => ref Owner.GetResource<T>(_token, AccessKind.Write);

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

    public QueryWriteChunk Current {
      get
      {
        var owner = Owner;
        owner.ValidateQueryAccess(_plan!, _token, AccessKind.Write);
        return new QueryWriteChunk(owner, _plan!, _token, _cursor.CurrentBinding, _cursor.CurrentChunk);
      }
    }

    public bool MoveNext() {
      Owner.ValidateQueryAccess(_plan!, _token, AccessKind.Write);
      return _cursor.MoveNext();
    }

    private readonly World Owner => _owner ?? throw new InvalidOperationException("Enumerator has no owning World.");
  }
}

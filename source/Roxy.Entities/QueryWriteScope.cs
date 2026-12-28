// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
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
  ///   exception of the earliest failed chunk is thrown here; what was already written stays written. Fails before
  ///   any chunk runs when the query declares a lookup that writes.
  /// </summary>
  public void ForEachParallel(IWriteChunkWork work) {
    ArgumentNullException.ThrowIfNull(work);
    var owner = Owner;
    owner.ValidateQueryAccess(_plan!, _token, AccessKind.Write);
    (_dispatch ?? new ChunkDispatch()).Run(owner, _plan!, _token, _since, null, work);
  }

  /// <summary>
  ///   Like <see cref="ForEachParallel(IWriteChunkWork)" />, for work that records commands. The work records into
  ///   the <c>Commands</c> of each chunk it is given, and when every chunk is done <paramref name="commands" />
  ///   holds what they recorded in the order of the chunks: what the same work would have recorded chunk after
  ///   chunk on one thread, whatever the number of threads. If the work throws, nothing it recorded is added to
  ///   <paramref name="commands" />. The buffer must be recording, and may belong to another World.
  /// </summary>
  public void ForEachParallel(IWriteChunkWork work, CommandBuffer commands) {
    ArgumentNullException.ThrowIfNull(work);
    ArgumentNullException.ThrowIfNull(commands);
    var owner = Owner;
    owner.ValidateQueryAccess(_plan!, _token, AccessKind.Write);
    CommandBuffer.RequireRecording(commands.State);
    (_dispatch ?? new ChunkDispatch()).Run(owner, _plan!, _token, _since, null, work, commands);
  }

  /// <summary>Enumerates the chunks the query selects.</summary>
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

  /// <summary>
  ///   Borrows the World resource of type <typeparamref name="T" /> for reading only, until this acquisition is
  ///   disposed. When systems run together, a resource only read by several of them is no conflict, while one
  ///   borrowed through <see cref="Resource{T}" /> counts as written.
  /// </summary>
  public ref readonly T ReadResource<T>() where T : unmanaged
    => ref Owner.GetResource<T>(_token, AccessKind.Read);

  /// <summary>Ends the access. Disposing it again does nothing.</summary>
  public void Dispose()
    => _owner?.Release(_token);

  private World Owner => _owner ?? throw new InvalidOperationException("Scope has no owning World.");

  /// <summary>Enumerates the chunks of a write traversal.</summary>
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

    /// <summary>The chunk at the current position.</summary>
    public QueryWriteChunk Current {
      get
      {
        var owner = Owner;
        owner.ValidateQueryAccess(_plan!, _token, AccessKind.Write);
        return new QueryWriteChunk(owner, _plan!, _token, _cursor.CurrentBinding, _cursor.CurrentChunk);
      }
    }

    /// <summary>Advances to the next selected chunk. Returns false when there is none.</summary>
    public bool MoveNext() {
      Owner.ValidateQueryAccess(_plan!, _token, AccessKind.Write);
      return _cursor.MoveNext();
    }

    private readonly World Owner => _owner ?? throw new InvalidOperationException("Enumerator has no owning World.");
  }
}

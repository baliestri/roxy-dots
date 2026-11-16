// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under zlib license.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.ExceptionServices;
using Roxy.Entities.Access;
using Roxy.Entities.Queries;
using Roxy.Entities.Storage;

namespace Roxy.Entities.Dispatch;

/// <summary>
///   Spreads the chunks of one traversal over the calling thread and the workers of a pool. It belongs to a
///   prepared query and is reused: the list of chunks only grows when a traversal selects more chunks than any
///   before it, so a warmed-up traversal allocates nothing.
/// </summary>
internal sealed class ChunkDispatch : IPoolWork {
  /// <summary>
  ///   How many chunks a traversal must have for each thread that takes part. Waking a thread costs about as
  ///   much as a few chunks of light work, so with fewer chunks than this per thread the threads would cost more
  ///   than they save.
  /// </summary>
  internal const int CHUNKS_PER_THREAD = 8;

  private readonly Lock _faultGate = new();
  private bool _active;
  private int _count;
  private Entry[] _entries = [];
  private ExceptionDispatchInfo? _fault;
  private int _faultIndex = int.MaxValue;
  private int _next;
  private World? _owner;
  private QueryPlan? _plan;
  private IReadChunkWork? _read;
  private volatile bool _stopped;
  private AccessToken _token;
  private IWriteChunkWork? _write;

  /// <summary>
  ///   Takes chunks until none is left or one failed. Every participating thread runs this same loop, the caller
  ///   included, and so does a caller that works alone.
  /// </summary>
  void IPoolWork.Run() {
    while (!_stopped) {
      var index = Interlocked.Increment(ref _next) - 1;
      if (index >= _count) {
        return;
      }

      try {
        Execute(index);
      }
      catch (Exception exception) {
        // Not swallowed: the failure of the earliest chunk is thrown to the caller once every thread stopped.
        Fail(index, exception);
        return;
      }
    }
  }

  /// <summary>
  ///   Runs the work on every chunk the plan selects. The caller holds the access the token stands for, and keeps
  ///   holding it until this returns, which is only after every thread finished.
  /// </summary>
  internal void Run(World owner, QueryPlan plan, AccessToken token, ulong since, IReadChunkWork? read,
    IWriteChunkWork? write) {
    if (_active) {
      throw new InvalidOperationException("This prepared query is already running a parallel traversal.");
    }

    _active = true;
    try {
      Collect(plan, since);
      if (_count == 0) {
        return;
      }

      _owner = owner;
      _plan = plan;
      _token = token;
      _read = read;
      _write = write;
      _next = 0;
      _stopped = false;
      // A thread is only woken for a share of the chunks that is worth it; the caller is one of the threads.
      // Without a pool, or with one that cannot take the work, the caller does all of it through the same loop.
      var threads = _count / CHUNKS_PER_THREAD;
      if (threads < 2 ||
          owner.Workers is not { } workers ||
          !workers.TryRun(this, threads - 1)) {
        ((IPoolWork)this).Run();
      }

      TakeFault()?.Throw();
    }
    finally {
      // Nothing of the traversal outlives it: neither the chunks nor the caller's work.
      Array.Clear(_entries, 0, _count);
      _count = 0;
      _owner = null;
      _plan = null;
      _read = null;
      _write = null;
      TakeFault();
      _active = false;
    }
  }

  // The calling thread walks the plan once. Chunks without rows, unchanged or without a selected row are left
  // out here, exactly as the sequential traversal leaves them out.
  private void Collect(QueryPlan plan, ulong since) {
    var cursor = new QueryCursor(plan, since);
    while (cursor.MoveNext()) {
      if (_count == _entries.Length) {
        Array.Resize(ref _entries, Math.Max(16, checked(_entries.Length * 2)));
      }

      _entries[_count++] = new Entry(cursor.CurrentBinding, cursor.CurrentChunk);
    }
  }

  private void Execute(int index) {
    var entry = _entries[index];
    if (_write is { } write) {
      write.Execute(new QueryWriteChunk(_owner!, _plan!, _token, entry.Binding, entry.Chunk));
      return;
    }

    _read!.Execute(new QueryReadChunk(_owner!, _plan!, _token, entry.Binding, entry.Chunk));
  }

  private void Fail(int index, Exception exception) {
    lock (_faultGate) {
      if (index < _faultIndex) {
        _faultIndex = index;
        _fault = ExceptionDispatchInfo.Capture(exception);
      }
    }

    _stopped = true;
  }

  // Leaves no failure behind for the next traversal.
  private ExceptionDispatchInfo? TakeFault() {
    lock (_faultGate) {
      var fault = _fault;
      _fault = null;
      _faultIndex = int.MaxValue;
      return fault;
    }
  }

  private readonly record struct Entry(QueryArchetypeBinding Binding, ChunkDescriptor Chunk);
}

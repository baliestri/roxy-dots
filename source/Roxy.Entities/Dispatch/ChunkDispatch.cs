// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using Roxy.Entities.Access;
using Roxy.Entities.Commands;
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

  // Set on a thread while it runs the work of a chunk. A traversal that records commands cannot start then: its
  // buffer would be handed the commands of every chunk of the outer traversal, from several threads at once.
  [ThreadStatic]
  private static bool _inChunk;

  // A plain monitor, not a Lock: .NET 8 has no Lock, and a monitor allocates nothing when a thread blocks on it.
  [SuppressMessage("Performance", "MA0158:Use System.Threading.Lock",
    Justification = "Lock does not exist on net8.0; one gate type serves every target.")]
  [SuppressMessage("ReSharper", "ChangeFieldTypeToSystemThreadingLock",
    Justification = "Lock does not exist on net8.0; one gate type serves every target.")]
  private readonly object _faultGate = new();

  private bool _active;
  private int _count;
  private Entry[] _entries = [];
  private ExceptionDispatchInfo? _fault;
  private int _faultIndex = int.MaxValue;
  private int _next;
  private World? _owner;
  private QueryPlan? _plan;
  private IReadChunkWork? _read;
  private StagingSet? _staging;
  private CommandStaging? _stagingPool;
  private volatile bool _stopped;
  private AccessToken _token;
  private IWriteChunkWork? _write;

  /// <summary>
  ///   Takes chunks until none is left or one failed. Every participating thread runs this same loop, the caller
  ///   included, and so does a caller that works alone.
  /// </summary>
  void IPoolWork.Run(int slot) {
    while (!_stopped) {
      var index = Interlocked.Increment(ref _next) - 1;
      if (index >= _count) {
        return;
      }

      try {
        Execute(index, slot);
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
  ///   holding it until this returns, which is only after every thread finished. With
  ///   <paramref name="commands" />, each chunk records into a buffer of its thread, and what was recorded reaches
  ///   <paramref name="commands" /> in the order of the chunks once all of them are done, or not at all if one of
  ///   them failed.
  /// </summary>
  internal void Run(World owner, QueryPlan plan, AccessToken token, ulong since, IReadChunkWork? read,
    IWriteChunkWork? write, CommandBuffer? commands = null) {
    if (_active) {
      throw new InvalidOperationException("This prepared query is already running a parallel traversal.");
    }

    if (plan.Definition.Lookups.HasWrites) {
      throw new InvalidOperationException(
        "A query that writes through a lookup cannot run in parallel: two threads could write the same entity.");
    }

    if (commands is not null &&
        _inChunk) {
      throw new InvalidOperationException(
        "A traversal that records commands cannot start inside the work of another parallel traversal.");
    }

    _active = true;
    try {
      Collect(plan, since);
      if (_count == 0) {
        return;
      }

      // A thread is only woken for a share of the chunks that is worth it; the caller is one of the threads.
      var threads = Math.Max(1, _count / CHUNKS_PER_THREAD);
      var workers = threads > 1 ? owner.Workers : null;
      threads = workers is null ? 1 : Math.Min(threads, workers.Workers + 1);
      if (commands is not null) {
        // The staging buffers belong to the World the commands are for, which need not be the one traversed, and
        // are this traversal's alone until it returns them.
        _stagingPool = commands.Owner.Staging;
        _staging = _stagingPool.Rent(threads);
      }

      _owner = owner;
      _plan = plan;
      _token = token;
      _read = read;
      _write = write;
      _next = 0;
      _stopped = false;
      // Without a pool, or with one that cannot take the work, the caller does all of it through the same loop.
      if (workers is null ||
          threads < 2 ||
          !workers.TryRun(this, threads - 1)) {
        ((IPoolWork)this).Run(0);
      }

      TakeFault()?.Throw();
      if (commands is not null) {
        Deliver(commands);
      }
    }
    finally {
      Clear();
    }
  }

  // Nothing of a traversal outlives it: neither the chunks nor the caller's work, nor what was recorded and not
  // delivered.
  private void Clear() {
    if (_staging is not null) {
      _stagingPool!.Return(_staging);
    }

    _staging = null;
    _stagingPool = null;
    Array.Clear(_entries, 0, _count);
    _count = 0;
    _owner = null;
    _plan = null;
    _read = null;
    _write = null;
    TakeFault();
    _active = false;
  }

  // The calling thread walks the plan once. Chunks without rows, unchanged or without a selected row are left
  // out here, exactly as the sequential traversal leaves them out.
  private void Collect(QueryPlan plan, ulong since) {
    var cursor = new QueryCursor(plan, since);
    while (cursor.MoveNext()) {
      if (_count == _entries.Length) {
        Array.Resize(ref _entries, Math.Max(16, checked(_entries.Length * 2)));
      }

      _entries[_count++] = new Entry { Binding = cursor.CurrentBinding, Chunk = cursor.CurrentChunk };
    }
  }

  private void Execute(int index, int slot) {
    ref var entry = ref _entries[index];
    var outer = _inChunk;
    _inChunk = true;
    try {
      if (_staging is not { } staging) {
        Execute(in entry, null);
        return;
      }

      // What this chunk records is one run of the buffer of its thread. Only this thread writes this entry.
      var commands = staging[slot];
      var mark = commands.BeginSegment();
      Execute(in entry, commands);
      entry.Slot = slot;
      entry.Recorded = commands.Since(mark);
    }
    finally {
      _inChunk = outer;
    }
  }

  private void Execute(in Entry entry, CommandBuffer? commands) {
    if (_write is { } write) {
      write.Execute(new QueryWriteChunk(_owner!, _plan!, _token, entry.Binding!, entry.Chunk!, commands));
      return;
    }

    _read!.Execute(new QueryReadChunk(_owner!, _plan!, _token, entry.Binding!, entry.Chunk!, commands));
  }

  // The calling thread hands over what the chunks recorded, in the order of the chunks, which is the order a
  // sequential traversal would have recorded it in. Room is made first, so the handover cannot stop halfway.
  private void Deliver(CommandBuffer commands) {
    var records = 0;
    var payload = 0;
    var created = 0;
    for (var index = 0; index < _count; index++) {
      var recorded = _entries[index].Recorded;
      records = checked(records + recorded.RecordCount);
      payload = checked(payload + recorded.PayloadBytes);
      created = checked(created + recorded.CreatedCount);
    }

    commands.Reserve(records, payload, created);
    for (var index = 0; index < _count; index++) {
      ref var entry = ref _entries[index];
      commands.Append(_staging![entry.Slot], entry.Recorded);
    }

    // The calling thread records into the buffer of slot 0 and can take any share of the chunks of a later run, up
    // to all of them when the pool is busy. Room for the whole run, made here once, keeps a warmed-up run from
    // growing that buffer on the calling thread however the chunks are shared.
    _staging![0].KeepRoomFor(records, payload, created);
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

  /// <summary>One selected chunk, and where the commands it recorded are once it ran.</summary>
  [StructLayout(LayoutKind.Auto)]
  private struct Entry {
    internal QueryArchetypeBinding? Binding;
    internal ChunkDescriptor? Chunk;
    internal CommandSegment Recorded;
    internal int Slot;
  }
}

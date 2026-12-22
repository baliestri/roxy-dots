// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.ExceptionServices;

namespace Roxy.Entities.Dispatch;

internal sealed class JobScheduler {
  private readonly object _completion = new();

  // A plain monitor, not a Lock: the first time a Lock blocks a thread it allocates its wait event, on whichever
  // thread blocked, so contention could break the allocation contract at any moment. A monitor allocates nothing.
  [SuppressMessage("Performance", "MA0158:Use System.Threading.Lock",
    Justification = "A Lock allocates its wait event the first time it blocks a thread; a monitor never allocates.")]
  [SuppressMessage("ReSharper", "ChangeFieldTypeToSystemThreadingLock",
    Justification = "A Lock allocates its wait event the first time it blocks a thread; a monitor never allocates.")]
  private readonly object _gate = new();

  private readonly Action _wakeWorkers;
  private bool _disposed;
  private int _freeCount;
  private int[] _freeSlots = new int[16];
  private int _inFlightCount;
  private int _nodeCount;
  private JobNode[] _nodes = new JobNode[16];
  private object?[] _payloadStorages = new object?[8];
  private int _readyCount;
  private int _readyHead;
  private JobRef[] _readyQueue = new JobRef[16];
  private long _stateEpoch;

  internal JobScheduler(Action wakeWorkers) {
    _wakeWorkers = wakeWorkers;
    for (var slot = 0; slot < _nodes.Length; slot++) _nodes[slot] = new JobNode { Slot = slot };
  }

  internal JobHandle ScheduleSingle<TJob>(WorkerPool pool, in TJob job, IJobRunner runner, int count,
    JobHandle dependsOn) where TJob : struct {
    ObjectDisposedException.ThrowIf(!TryScheduleCore(pool, in job, runner, count, 1, false, dependsOn, out var handle),
      pool);
    return handle;
  }

  // Returns false, having scheduled nothing, once the pool is disposed, so that a caller can run the job itself.
  internal bool TryScheduleSingle<TJob>(WorkerPool pool, in TJob job, IJobRunner runner, int count,
    JobHandle dependsOn, out JobHandle handle) where TJob : struct
    => TryScheduleCore(pool, in job, runner, count, 1, false, dependsOn, out handle);

  internal bool TryScheduleParallel<TJob>(WorkerPool pool, in TJob job, IJobRunner runner, int count,
    int batchCount, JobHandle dependsOn, out JobHandle handle) where TJob : struct
    => TryScheduleCore(pool, in job, runner, count, batchCount, true, dependsOn, out handle);

  internal JobHandle CombineDependencies(WorkerPool pool, ReadOnlySpan<JobHandle> jobs) {
    var uniqueParents = jobs.Length <= 8
      ? stackalloc JobRef[8]
      : new JobRef[jobs.Length];
    var uniqueCount = CollectUniqueParents(pool, jobs, uniqueParents);

    if (uniqueCount == 0) {
      return default;
    }

    if (uniqueCount == 1) {
      return new JobHandle(pool, uniqueParents[0].Slot, uniqueParents[0].Version);
    }

    JobHandle handle;
    bool pulseCompletion;
    lock (_gate) {
      ObjectDisposedException.ThrowIf(_disposed, pool);
      var node = RentNodeLocked();
      node.ResetForSchedule(null, null, 0, 0, 0, false);
      handle = AttachCombinedParentsLocked(pool, node, uniqueParents[..uniqueCount], out pulseCompletion);
    }

    if (pulseCompletion) {
      PulseCompletion();
    }

    return handle;
  }

  internal bool IsCompleted(int slot, int version) {
    lock (_gate) {
      var node = _nodes[slot];
      return node.Version != version ||
             node.State is JobState.Completed or JobState.Faulted or JobState.Free;
    }
  }

  internal void Complete(int slot, int version) {
    ExceptionDispatchInfo? fault = null;
    while (true) {
      bool done;
      long epoch;
      lock (_gate) {
        epoch = Volatile.Read(ref _stateEpoch);
        var node = _nodes[slot];
        if (node.Version != version ||
            node.State == JobState.Free) {
          return;
        }

        if (node.State is JobState.Completed or JobState.Faulted) {
          fault = node.Fault;
          node.Observed = true;
          RecycleIfObservedLocked(node);
          done = true;
        }
        else {
          done = false;
        }
      }

      if (done) {
        fault?.Throw();
        return;
      }

      if (TryRunOneStep()) {
        continue;
      }

      lock (_completion) {
        if (Volatile.Read(ref _stateEpoch) == epoch &&
            Volatile.Read(ref _readyCount) == 0) {
          Monitor.Wait(_completion);
        }
      }
    }
  }

  internal bool TryRunOneStep() {
    JobNode? node;
    lock (_gate) {
      node = DequeueReadyLocked();
    }

    if (node is null) {
      return false;
    }

    ExecuteNodeStep(node);
    return true;
  }

  internal void MarkDisposingAndWait() {
    lock (_gate) {
      _disposed = true;
    }

    while (true) {
      long epoch;
      lock (_gate) {
        if (_inFlightCount == 0) {
          return;
        }

        epoch = Volatile.Read(ref _stateEpoch);
      }

      if (TryRunOneStep()) {
        continue;
      }

      lock (_completion) {
        if (Volatile.Read(ref _stateEpoch) == epoch &&
            Volatile.Read(ref _readyCount) == 0) {
          Monitor.Wait(_completion);
        }
      }
    }
  }

  private static int CollectUniqueParents(WorkerPool pool, ReadOnlySpan<JobHandle> jobs, Span<JobRef> uniqueParents) {
    var uniqueCount = 0;
    foreach (var candidate in jobs) {
      if (candidate.Pool is null) {
        continue;
      }

      if (!ReferenceEquals(candidate.Pool, pool)) {
        candidate.Complete();
        continue;
      }

      var candidateRef = new JobRef(candidate.Slot, candidate.Version);
      if (!ContainsJobRef(uniqueParents[..uniqueCount], candidateRef)) {
        uniqueParents[uniqueCount++] = candidateRef;
      }
    }

    return uniqueCount;
  }

  private static bool ContainsJobRef(ReadOnlySpan<JobRef> items, JobRef target) {
    foreach (var jobRef in items)
      if (jobRef == target) {
        return true;
      }

    return false;
  }

  private JobHandle AttachCombinedParentsLocked(WorkerPool pool, JobNode node, ReadOnlySpan<JobRef> parents,
    out bool pulseCompletion) {
    ExceptionDispatchInfo? fault = null;
    var pending = 0;

    foreach (var parentRef in parents) {
      var parent = _nodes[parentRef.Slot];
      if (parent.Version != parentRef.Version ||
          parent.State is JobState.Free or JobState.Completed) {
        continue;
      }

      if (parent.State == JobState.Faulted) {
        fault ??= parent.Fault;
        continue;
      }

      parent.AddDependent(node.Slot, node.Version);
      pending++;
    }

    _inFlightCount++;
    pulseCompletion = false;
    if (fault is not null) {
      node.Fault = fault;
      node.State = JobState.Faulted;
      FinishNodeLocked(node, out var _, out pulseCompletion);
    }
    else if (pending == 0) {
      node.State = JobState.Completed;
      FinishNodeLocked(node, out var _, out pulseCompletion);
    }
    else {
      node.RemainingDependencies = pending;
      node.State = JobState.Pending;
    }

    return new JobHandle(pool, node.Slot, node.Version);
  }

  private bool TryScheduleCore<TJob>(WorkerPool pool, in TJob job, IJobRunner runner, int count, int batchCount,
    bool isParallel, JobHandle dependsOn, out JobHandle handle) where TJob : struct {
    if (dependsOn.Pool is not null &&
        !ReferenceEquals(dependsOn.Pool, pool)) {
      dependsOn.Complete();
      dependsOn = default;
    }

    var typeIndex = JobTypeSlot<TJob>.Index;
    JobPayloadStorage<TJob> storage;
    lock (_gate) {
      if (_disposed) {
        handle = default;
        return false;
      }

      storage = GetOrCreateStorageLocked<TJob>(typeIndex);
    }

    var payloadSlot = storage.Rent(in job);
    bool shouldWake;
    bool pulseCompletion;

    lock (_gate) {
      if (_disposed) {
        storage.Release(payloadSlot);
        handle = default;
        return false;
      }

      var node = RentNodeLocked();
      node.ResetForSchedule(runner, storage, payloadSlot, count, batchCount, isParallel);
      _inFlightCount++;
      handle = AttachOrEnqueueNodeLocked(pool, node, dependsOn, out shouldWake, out pulseCompletion);
    }

    if (pulseCompletion) {
      PulseCompletion();
    }

    if (shouldWake) {
      _wakeWorkers();
    }

    return true;
  }

  private JobHandle AttachOrEnqueueNodeLocked(WorkerPool pool, JobNode node, JobHandle dependsOn, out bool shouldWake,
    out bool pulseCompletion) {
    shouldWake = false;
    pulseCompletion = false;

    if (dependsOn.Pool is not null) {
      var parent = _nodes[dependsOn.Slot];
      if (parent.Version == dependsOn.Version &&
          parent.State != JobState.Free) {
        if (parent.State == JobState.Faulted) {
          node.Fault = parent.Fault;
          node.State = JobState.Faulted;
          node.ReleasePayload();
          FinishNodeLocked(node, out var _, out pulseCompletion);
          return new JobHandle(pool, node.Slot, node.Version);
        }

        if (parent.State != JobState.Completed) {
          node.RemainingDependencies = 1;
          node.State = JobState.Pending;
          parent.AddDependent(node.Slot, node.Version);
          return new JobHandle(pool, node.Slot, node.Version);
        }
      }
    }

    node.State = JobState.Ready;
    EnqueueReadyLocked(node);
    shouldWake = true;
    return new JobHandle(pool, node.Slot, node.Version);
  }

  private void ExecuteNodeStep(JobNode node) {
    if (!node.IsParallel) {
      ExecuteSingleNode(node);
      return;
    }

    ExecuteParallelNode(node);
  }

  private void ExecuteSingleNode(JobNode node) {
    try {
      node.Runner?.ExecuteSingle(node.PayloadStorage!, node.PayloadSlot, node.TotalCount);
    }
    catch (Exception exception) {
      Interlocked.CompareExchange(ref node.Fault, ExceptionDispatchInfo.Capture(exception), null);
    }
    finally {
      CompleteNodeExecution(node);
    }
  }

  private void ExecuteParallelNode(JobNode node) {
    try {
      while (true) {
        var nextAfter = Interlocked.Add(ref node.NextIndex, node.BatchCount);
        var start = nextAfter - node.BatchCount;
        if (start >= node.TotalCount) {
          break;
        }

        var count = Math.Min(node.BatchCount, node.TotalCount - start);
        try {
          node.Runner!.ExecuteRange(node.PayloadStorage!, node.PayloadSlot, start, count);
        }
        catch (Exception exception) {
          Interlocked.CompareExchange(ref node.Fault, ExceptionDispatchInfo.Capture(exception), null);
          Volatile.Write(ref node.NextIndex, node.TotalCount);
          break;
        }
      }
    }
    finally {
      CompleteParallelParticipation(node);
    }
  }

  // DequeueReadyLocked hands a parallel node out, and counts the thread in, under the gate. Leaving and finishing
  // must happen under the same hold: otherwise a thread could join a node between its last participant leaving
  // and its completion, and the node would complete, and go back to the free list, twice.
  private void CompleteParallelParticipation(JobNode node) {
    bool wakeWorkers;
    bool pulseCompletion;
    lock (_gate) {
      if (--node.ActiveWorkers != 0) {
        return;
      }

      node.ReleasePayload();
      node.State = node.Fault is null ? JobState.Completed : JobState.Faulted;
      FinishNodeLocked(node, out wakeWorkers, out pulseCompletion);
    }

    if (pulseCompletion) {
      PulseCompletion();
    }

    if (wakeWorkers) {
      _wakeWorkers();
    }
  }

  private void CompleteNodeExecution(JobNode node) {
    bool wakeWorkers;
    bool pulseCompletion;
    lock (_gate) {
      node.ReleasePayload();
      node.State = node.Fault is null ? JobState.Completed : JobState.Faulted;
      FinishNodeLocked(node, out wakeWorkers, out pulseCompletion);
    }

    if (pulseCompletion) {
      PulseCompletion();
    }

    if (wakeWorkers) {
      _wakeWorkers();
    }
  }

  private void FinishNodeLocked(JobNode node, out bool wakeWorkers, out bool pulseCompletion) {
    _inFlightCount--;
    var fault = node.Fault;
    wakeWorkers = false;
    pulseCompletion = true;

    for (var index = 0; index < node.DependentCount; index++) {
      var depRef = node.Dependents[index];
      var dep = _nodes[depRef.Slot];
      if (dep.Version != depRef.Version ||
          dep.State != JobState.Pending) {
        continue;
      }

      if (fault is not null) {
        dep.Fault ??= fault;
        dep.State = JobState.Faulted;
        dep.ReleasePayload();
        FinishNodeLocked(dep, out var childWake, out var _);
        wakeWorkers |= childWake;
        continue;
      }

      if (--dep.RemainingDependencies == 0) {
        if (dep.Runner is null) {
          dep.State = JobState.Completed;
          FinishNodeLocked(dep, out var childWake, out var _);
          wakeWorkers |= childWake;
        }
        else {
          dep.State = JobState.Ready;
          EnqueueReadyLocked(dep);
          wakeWorkers = true;
        }
      }
    }

    if (fault is null) {
      node.Observed = true;
      RecycleIfObservedLocked(node);
    }

    PruneReadyHeadLocked();
    Volatile.Write(ref _stateEpoch, _stateEpoch + 1);
  }

  private void PulseCompletion() {
    lock (_completion) {
      Monitor.PulseAll(_completion);
    }
  }

  private JobNode? DequeueReadyLocked() {
    while (_readyCount > 0) {
      var entry = _readyQueue[_readyHead];
      if (IsReadyEntryStale(entry)) {
        PopReadyHeadLocked();
        continue;
      }

      var node = _nodes[entry.Slot];
      if (!node.IsParallel) {
        PopReadyHeadLocked();
        node.State = JobState.Running;
        node.ActiveWorkers = 1;
        return node;
      }

      node.State = JobState.Running;
      node.ActiveWorkers++;
      return node;
    }

    return null;
  }

  private bool IsReadyEntryStale(JobRef entry) {
    var node = _nodes[entry.Slot];
    if (node.Version != entry.Version ||
        node.State is not (JobState.Ready or JobState.Running)) {
      return true;
    }

    return node.IsParallel && Volatile.Read(ref node.NextIndex) >= node.TotalCount;
  }

  private void PruneReadyHeadLocked() {
    while (_readyCount > 0 &&
           IsReadyEntryStale(_readyQueue[_readyHead])) PopReadyHeadLocked();
  }

  private void PopReadyHeadLocked() {
    _readyHead = (_readyHead + 1) % _readyQueue.Length;
    Volatile.Write(ref _readyCount, _readyCount - 1);
  }

  private void EnqueueReadyLocked(JobNode node) {
    PruneReadyHeadLocked();
    if (_readyCount == _readyQueue.Length) {
      CompactOrGrowReadyQueueLocked();
    }

    var tail = (_readyHead + _readyCount) % _readyQueue.Length;
    _readyQueue[tail] = new JobRef(node.Slot, node.Version);
    Volatile.Write(ref _readyCount, _readyCount + 1);
  }

  private void CompactOrGrowReadyQueueLocked() {
    var liveCount = 0;
    for (var index = 0; index < _readyCount; index++) {
      var entry = _readyQueue[(_readyHead + index) % _readyQueue.Length];
      if (!IsReadyEntryStale(entry)) {
        liveCount++;
      }
    }

    var targetLength = liveCount == _readyQueue.Length ? _readyQueue.Length * 2 : _readyQueue.Length;
    var rebuilt = liveCount == _readyQueue.Length ? new JobRef[targetLength] : _readyQueue;
    var writeIndex = 0;
    if (ReferenceEquals(rebuilt, _readyQueue)) {
      // Write compacted order starting from _readyHead when reusing _readyQueue in place.
      var tempHead = _readyHead;
      for (var index = 0; index < _readyCount; index++) {
        var entry = _readyQueue[(tempHead + index) % _readyQueue.Length];
        if (!IsReadyEntryStale(entry)) {
          _readyQueue[(tempHead + writeIndex) % _readyQueue.Length] = entry;
          writeIndex++;
        }
      }

      Volatile.Write(ref _readyCount, writeIndex);
      return;
    }

    for (var index = 0; index < _readyCount; index++) {
      var entry = _readyQueue[(_readyHead + index) % _readyQueue.Length];
      if (!IsReadyEntryStale(entry)) {
        rebuilt[writeIndex++] = entry;
      }
    }

    _readyQueue = rebuilt;
    _readyHead = 0;
    Volatile.Write(ref _readyCount, writeIndex);
  }

  private JobNode RentNodeLocked() {
    if (_freeCount > 0) {
      return _nodes[_freeSlots[--_freeCount]];
    }

    var slot = _nodeCount++;
    if (slot == _nodes.Length) {
      var previousLength = _nodes.Length;
      Array.Resize(ref _nodes, previousLength * 2);
      for (var index = previousLength; index < _nodes.Length; index++) _nodes[index] = new JobNode { Slot = index };
    }

    return _nodes[slot];
  }

  private void RecycleIfObservedLocked(JobNode node) {
    if (!node.Observed ||
        node.State is not (JobState.Completed or JobState.Faulted)) {
      return;
    }

    node.State = JobState.Free;
    node.Version++;
    node.Fault = null;
    node.DependentCount = 0;

    if (_freeCount == _freeSlots.Length) {
      Array.Resize(ref _freeSlots, _freeSlots.Length * 2);
    }

    _freeSlots[_freeCount++] = node.Slot;
  }

  private JobPayloadStorage<TJob> GetOrCreateStorageLocked<TJob>(int typeIndex) where TJob : struct {
    if (typeIndex >= _payloadStorages.Length) {
      var newSize = _payloadStorages.Length;
      while (newSize <= typeIndex) newSize *= 2;
      Array.Resize(ref _payloadStorages, newSize);
    }

    var existing = _payloadStorages[typeIndex];
    if (existing is not null) {
      return (JobPayloadStorage<TJob>)existing;
    }

    var created = new JobPayloadStorage<TJob>();
    _payloadStorages[typeIndex] = created;
    return created;
  }
}

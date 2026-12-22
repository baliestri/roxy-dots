// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics;
using System.Runtime.ExceptionServices;
using Roxy.Entities.Dispatch;

namespace Roxy.Entities;

/// <summary>
///   Threads an application lends to a <see cref="Runtime" /> to run parallel work on. The thread that asks for
///   the work takes part in it too, so a pool of three workers runs work on four threads. The application owns
///   the pool: a runtime never disposes it, and one pool can serve several runtimes.
/// </summary>
public sealed class WorkerPool : IDisposable {
  private const int FREE = 0;
  private const int TAKEN = 1;
  private const int SPIN_ITERATIONS = 32;

  // A tenth of a millisecond.
  private readonly static long _spinTicks = Stopwatch.Frequency / 10_000;

  [ThreadStatic]
  private static bool _isWorkerThread;

  // A plain monitor, not an event: waiting on it allocates nothing, the first time included, and a run that
  // allocates nothing is part of the contract.
  private readonly object _finished = new();
  private readonly JobScheduler _jobs;
  private readonly Thread[] _threads;
  private readonly SemaphoreSlim[] _wake;
  private readonly int[] _workerSync;
  private int _disposed;
  private ExceptionDispatchInfo? _fault;
  private int _owner = FREE;
  private int _ownerThread;
  private int _pending;
  private volatile bool _stopping;
  private IPoolWork? _work;

  /// <summary>Creates the worker threads. Zero is valid and creates none.</summary>
  /// <param name="workers">The number of threads, not counting the one that asks for work.</param>
  public WorkerPool(int workers) : this(workers, !IsMultithreadingSupported) { }

  internal WorkerPool(int workers, bool forceSingleThreaded) {
    ArgumentOutOfRangeException.ThrowIfNegative(workers);
    var effectiveWorkers = forceSingleThreaded ? 0 : workers;
    _jobs = new JobScheduler(WakeAllWorkers);

    if (effectiveWorkers == 0) {
      Workers = 0;
      _wake = [];
      _threads = [];
      _workerSync = [];
      return;
    }

    var wake = new SemaphoreSlim[effectiveWorkers];
    var threads = new Thread[effectiveWorkers];
    var workerSync = new int[effectiveWorkers];
    var started = 0;
    var created = 0;
    try {
      for (var index = 0; index < effectiveWorkers; index++) {
        wake[index] = new SemaphoreSlim(0);
        created++;
        threads[index] = new Thread(Serve) { IsBackground = true, Name = $"Roxy worker {index + 1}" };
      }

      // Every field a worker reads exists before the first one starts.
      _wake = wake;
      _threads = threads;
      _workerSync = workerSync;
      for (; started < effectiveWorkers; started++) threads[started].Start(started);
      Workers = effectiveWorkers;
    }
    catch (Exception exception) when (exception is PlatformNotSupportedException or NotSupportedException) {
      _stopping = true;
      for (var index = 0; index < started; index++) wake[index].Release();
      for (var index = 0; index < started; index++) threads[index].Join();
      for (var index = 0; index < created; index++) wake[index].Dispose();
      _stopping = false;
      Workers = 0;
      _wake = [];
      _threads = [];
      _workerSync = [];
    }
  }

  /// <summary>Gets whether background OS/runtime worker threads can be spawned on the current platform.</summary>
  public static bool IsMultithreadingSupported { get; } = DetectThreadSupport();

  /// <summary>The number of worker threads this pool was created with.</summary>
  public int Workers { get; }

  internal int LiveThreads {
    get
    {
      var live = 0;
      foreach (var thread in _threads)
        if (thread.IsAlive) {
          live++;
        }

      return live;
    }
  }

  /// <summary>
  ///   Ends the worker threads, after the work in progress, and waits for them. Whatever is asked of the pool
  ///   afterwards runs on the thread that asks. Repeating the call does nothing.
  /// </summary>
  public void Dispose() {
    if (_isWorkerThread ||
        Volatile.Read(ref _owner) == TAKEN &&
        Volatile.Read(ref _ownerThread) == Environment.CurrentManagedThreadId) {
      throw new InvalidOperationException("A worker pool cannot be disposed from inside the work it is running.");
    }

    if (Interlocked.Exchange(ref _disposed, 1) != 0) {
      return;
    }

    _jobs.MarkDisposingAndWait();

    // Taking ownership and never giving it back is what makes the pool unavailable from now on.
    var wait = new SpinWait();
    while (Interlocked.CompareExchange(ref _owner, TAKEN, FREE) != FREE) wait.SpinOnce();

    _stopping = true;
    foreach (var wake in _wake) wake.Release();
    foreach (var thread in _threads) thread.Join();
    foreach (var wake in _wake) wake.Dispose();
  }

  private static bool DetectThreadSupport() {
    if (!OperatingSystem.IsBrowser() &&
        !OperatingSystem.IsWasi()) {
      return true;
    }

    try {
      var probe = new Thread(static () => { }) { IsBackground = true };
      probe.Start();
      return true;
    }
    catch (Exception exception) when (exception is PlatformNotSupportedException or NotSupportedException) {
      return false;
    }
  }

  internal JobHandle ScheduleSingle<TJob>(in TJob job, IJobRunner runner, int count, JobHandle dependsOn)
    where TJob : struct
    => _jobs.ScheduleSingle(this, in job, runner, count, dependsOn);

  internal bool TryScheduleSingle<TJob>(in TJob job, IJobRunner runner, int count, JobHandle dependsOn,
    out JobHandle handle) where TJob : struct
    => _jobs.TryScheduleSingle(this, in job, runner, count, dependsOn, out handle);

  internal bool TryScheduleParallel<TJob>(in TJob job, IJobRunner runner, int count, int batchCount,
    JobHandle dependsOn, out JobHandle handle) where TJob : struct
    => _jobs.TryScheduleParallel(this, in job, runner, count, batchCount, dependsOn, out handle);

  internal JobHandle CombineJobDependencies(ReadOnlySpan<JobHandle> jobs)
    => _jobs.CombineDependencies(this, jobs);

  internal bool IsJobCompleted(int slot, int version)
    => _jobs.IsCompleted(slot, version);

  internal void CompleteJob(int slot, int version)
    => _jobs.Complete(slot, version);

  /// <summary>
  ///   Runs <paramref name="work" /> on the calling thread and on up to <paramref name="workers" /> workers, and
  ///   returns when all of them finished. Waking a thread has a cost, so the caller asks only for the workers
  ///   the work can keep busy; the others stay asleep. Returns false, without waiting and without running
  ///   anything, when the pool cannot take the work: no worker was asked for, it has none, it was disposed, it is
  ///   busy, or the caller is itself a worker thread. The caller then does the work alone.
  /// </summary>
  internal bool TryRun(IPoolWork work, int workers = int.MaxValue) {
    var woken = Math.Min(workers, Workers);
    if (woken <= 0 ||
        _isWorkerThread ||
        Interlocked.CompareExchange(ref _owner, TAKEN, FREE) != FREE) {
      return false;
    }

    Volatile.Write(ref _ownerThread, Environment.CurrentManagedThreadId);
    _work = work;
    lock (_finished) {
      _pending = woken;
    }

    for (var index = 0; index < woken; index++) {
      Volatile.Write(ref _workerSync[index], 1);
      _wake[index].Release();
    }

    ExceptionDispatchInfo? fault;
    try {
      work.Run(0);
    }
    finally {
      // The workers hold references into the caller's work, so nothing continues before they are done.
      var deadline = Stopwatch.GetTimestamp() + _spinTicks;
      while (Volatile.Read(ref _pending) != 0 &&
             Stopwatch.GetTimestamp() < deadline)
        Thread.SpinWait(SPIN_ITERATIONS);

      lock (_finished) {
        while (_pending != 0) Monitor.Wait(_finished);
      }

      fault = _fault;
      _fault = null;
      _work = null;
      Volatile.Write(ref _ownerThread, 0);
      Volatile.Write(ref _owner, FREE);
    }

    // An exception of the caller's own participation already left through the finally and wins.
    fault?.Throw();
    return true;
  }

  private void WakeAllWorkers() {
    foreach (var wake in _wake)
      if (wake.CurrentCount == 0) {
        wake.Release();
      }
  }

  // Waking a blocked thread costs far more than a short spin, and work tends to come in bursts: the systems of
  // a frame run one after another. So a worker that just finished looks for more work for a moment before it
  // blocks, and blocks for as long as it takes once that moment passed.
  private static void Await(SemaphoreSlim wake) {
    if (wake.Wait(0)) {
      return;
    }

    var deadline = Stopwatch.GetTimestamp() + _spinTicks;
    while (Stopwatch.GetTimestamp() < deadline) {
      Thread.SpinWait(SPIN_ITERATIONS);
      if (wake.Wait(0)) {
        return;
      }
    }

    wake.Wait();
  }

  private void Serve(object? state) {
    _isWorkerThread = true;
    var index = (int)state!;
    var wake = _wake[index];
    while (true) {
      Await(wake);
      if (_stopping) {
        return;
      }

      if (Interlocked.Exchange(ref _workerSync[index], 0) == 1) {
        try {
          // Workers are woken in order, so the slots of one piece of work are the caller's zero and then these.
          _work!.Run(index + 1);
        }
        catch (Exception exception) {
          // Not swallowed: the first one is handed to the thread that asked for the work.
          Interlocked.CompareExchange(ref _fault, ExceptionDispatchInfo.Capture(exception), null);
        }
        finally {
          lock (_finished) {
            if (--_pending == 0) {
              Monitor.Pulse(_finished);
            }
          }
        }
      }

      while (!_stopping &&
             Volatile.Read(ref _workerSync[index]) == 0 &&
             _jobs.TryRunOneStep()) {
      }
    }
  }
}

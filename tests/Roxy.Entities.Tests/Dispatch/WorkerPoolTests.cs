// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using Roxy.Entities.Dispatch;

namespace Roxy.Entities.Tests.Dispatch;

/// <summary>
///   Exercises the threads an application lends to a runtime: who takes part in a piece of work, when the pool
///   says it is not available, and what disposal leaves behind. Nothing here waits for time to pass; every
///   wait is for a signal and has a limit.
/// </summary>
[SuppressMessage("ReSharper", "AccessToDisposedClosure",
  Justification = "The pool only returns, or the thread is only joined, after every closure finished; nothing " +
                  "captured is disposed while a closure can still run.")]
public sealed class WorkerPoolTests {
  private const int WORKERS = 3;
  private readonly static TimeSpan _limit = TimeSpan.FromSeconds(30);

  [Fact]
  public void Workers_is_the_number_of_threads_asked_for() {
    using var pool = new WorkerPool(WORKERS);
    Assert.Equal(WORKERS, pool.Workers);
    Assert.Equal(WORKERS, pool.LiveThreads);
  }

  [Fact]
  public void A_negative_number_of_workers_is_rejected()
    => Assert.Throws<ArgumentOutOfRangeException>(static () => new WorkerPool(-1));

  [Fact]
  public void A_pool_without_workers_creates_no_thread_and_is_never_available() {
    using var pool = new WorkerPool(0);
    var runs = 0;
    Assert.Equal(0, pool.LiveThreads);
    Assert.False(pool.TryRun(new Callback(() => runs++)));
    Assert.Equal(0, runs);
  }

  [Fact]
  public void The_work_runs_once_on_the_caller_and_once_on_every_worker() {
    using var pool = new WorkerPool(WORKERS);
    using var together = new Barrier(WORKERS + 1);
    var threads = new ConcurrentDictionary<int, string?>();
    var arrived = 0;
    var finished = 0;

    var ran = pool.TryRun(new Callback(() =>
    {
      // Nobody passes until all four are here, so one thread cannot take part twice.
      if (together.SignalAndWait(_limit)) {
        Interlocked.Increment(ref arrived);
      }

      threads[Environment.CurrentManagedThreadId] = Thread.CurrentThread.Name;
      Interlocked.Increment(ref finished);
    }));

    Assert.True(ran);
    Assert.Equal(WORKERS + 1, arrived);
    // Returning means every participation ended, not only the caller's.
    Assert.Equal(WORKERS + 1, finished);
    Assert.Equal(WORKERS + 1, threads.Count);
    Assert.True(threads.ContainsKey(Environment.CurrentManagedThreadId));
    Assert.Equal(WORKERS, threads.Values.Count(static name
      => name is not null && name.StartsWith("Roxy worker ", StringComparison.Ordinal)));
  }

  [Theory]
  [InlineData(1)]
  [InlineData(2)]
  public void Only_as_many_workers_as_asked_for_take_part(int asked) {
    using var pool = new WorkerPool(WORKERS);
    using var together = new Barrier(asked + 1);
    var threads = new ConcurrentDictionary<int, bool>();
    var runs = 0;

    Assert.True(pool.TryRun(new Callback(() =>
    {
      together.SignalAndWait(_limit);
      threads[Environment.CurrentManagedThreadId] = true;
      Interlocked.Increment(ref runs);
    }), asked));

    Assert.Equal(asked + 1, runs);
    Assert.Equal(asked + 1, threads.Count);
    // The workers that were left alone are still there for the next piece of work.
    AssertAllTakePart(pool);
  }

  [Theory]
  [InlineData(WORKERS)]
  [InlineData(2)]
  public void Each_participation_is_told_its_own_slot_and_the_caller_is_slot_zero(int asked) {
    using var pool = new WorkerPool(WORKERS);
    var work = new SlotRecorder();

    Assert.True(pool.TryRun(work, asked));

    // The slots are dense: the caller and then the workers that were woken, with none skipped.
    Assert.Equal(Enumerable.Range(0, asked + 1), work.Slots.Keys.Order());
    Assert.Equal(Environment.CurrentManagedThreadId, work.Slots[0]);
    Assert.Equal(asked + 1, work.Slots.Values.Distinct().Count());
  }

  [Fact]
  public void Asking_for_more_workers_than_the_pool_has_uses_all_of_them() {
    using var pool = new WorkerPool(WORKERS);
    var runs = 0;
    Assert.True(pool.TryRun(new Callback(() => Interlocked.Increment(ref runs)), WORKERS + 5));
    Assert.Equal(WORKERS + 1, runs);
  }

  [Theory]
  [InlineData(0)]
  [InlineData(-1)]
  public void Asking_for_no_worker_is_not_work_for_the_pool(int asked) {
    using var pool = new WorkerPool(WORKERS);
    var runs = 0;
    Assert.False(pool.TryRun(new Callback(() => runs++), asked));
    Assert.Equal(0, runs);
    AssertAllTakePart(pool);
  }

  [Fact]
  public void The_pool_serves_one_piece_of_work_after_another() {
    using var pool = new WorkerPool(WORKERS);
    var runs = 0;
    var work = new Callback(() => Interlocked.Increment(ref runs));
    for (var round = 0; round < 100; round++) Assert.True(pool.TryRun(work));

    Assert.Equal(100 * (WORKERS + 1), runs);
  }

  [Fact]
  public void A_busy_pool_is_not_available_and_does_not_make_the_second_caller_wait() {
    using var pool = new WorkerPool(WORKERS);
    using var entered = new ManualResetEventSlim();
    using var release = new ManualResetEventSlim();
    var firstRan = false;
    var first = new Thread(() => firstRan = pool.TryRun(new Callback(() =>
    {
      entered.Set();
      release.Wait(_limit);
    })));
    first.Start();
    Assert.True(entered.Wait(_limit, TestContext.Current.CancellationToken));

    var runs = 0;
    var secondRan = pool.TryRun(new Callback(() => runs++));
    release.Set();

    Assert.True(first.Join(_limit));
    Assert.False(secondRan);
    Assert.Equal(0, runs);
    Assert.True(firstRan);
  }

  [Fact]
  public void Work_started_from_inside_the_work_is_not_available_on_any_thread() {
    using var pool = new WorkerPool(WORKERS);
    using var together = new Barrier(WORKERS + 1);
    var innerRuns = 0;
    var accepted = 0;
    var inner = new Callback(() => Interlocked.Increment(ref innerRuns));

    Assert.True(pool.TryRun(new Callback(() =>
    {
      together.SignalAndWait(_limit);
      if (pool.TryRun(inner)) {
        Interlocked.Increment(ref accepted);
      }
    })));

    Assert.Equal(0, accepted);
    Assert.Equal(0, innerRuns);
  }

  [Fact]
  public void A_worker_thread_cannot_borrow_another_pool_either() {
    using var pool = new WorkerPool(1);
    using var other = new WorkerPool(1);
    using var together = new Barrier(2);
    var accepted = 0;
    var inner = new Callback(static () => { });
    var callerThread = Environment.CurrentManagedThreadId;

    Assert.True(pool.TryRun(new Callback(() =>
    {
      together.SignalAndWait(_limit);
      // The caller is an ordinary thread and may use the other pool; the worker may not.
      if (Environment.CurrentManagedThreadId != callerThread &&
          other.TryRun(inner)) {
        Interlocked.Increment(ref accepted);
      }
    })));

    Assert.Equal(0, accepted);
  }

  [Fact]
  public void Disposal_ends_every_thread_and_can_be_repeated() {
    var pool = new WorkerPool(WORKERS);
    pool.Dispose();
    Assert.Equal(0, pool.LiveThreads);
    pool.Dispose();
    Assert.Equal(WORKERS, pool.Workers);
  }

  [Fact]
  public void A_disposed_pool_is_not_available() {
    var pool = new WorkerPool(WORKERS);
    pool.Dispose();
    var runs = 0;
    Assert.False(pool.TryRun(new Callback(() => runs++)));
    Assert.Equal(0, runs);
  }

  [Fact]
  public void Disposal_waits_for_the_work_in_progress() {
    var pool = new WorkerPool(WORKERS);
    using var entered = new ManualResetEventSlim();
    using var release = new ManualResetEventSlim();
    var finished = 0;
    var ran = false;
    var running = new Thread(() => ran = pool.TryRun(new Callback(() =>
    {
      entered.Set();
      release.Wait(_limit);
      Interlocked.Increment(ref finished);
    })));
    running.Start();
    Assert.True(entered.Wait(_limit, TestContext.Current.CancellationToken));

    var finishedAtDisposal = -1;
    var disposing = new Thread(() =>
    {
      pool.Dispose();
      finishedAtDisposal = Volatile.Read(ref finished);
    });
    disposing.Start();
    release.Set();

    Assert.True(running.Join(_limit));
    Assert.True(disposing.Join(_limit));
    Assert.True(ran);
    // Disposal only returned once all four participations were over.
    Assert.Equal(WORKERS + 1, finishedAtDisposal);
    Assert.Equal(0, pool.LiveThreads);
  }

  [Fact]
  [SuppressMessage("ReSharper", "DisposeOnUsingVariable",
    Justification = "The explicit call is the scenario: it must be rejected, and the using still cleans up.")]
  public void Disposing_the_pool_from_inside_its_work_is_rejected() {
    using var pool = new WorkerPool(WORKERS);
    using var together = new Barrier(WORKERS + 1);
    var rejected = 0;

    Assert.True(pool.TryRun(new Callback(() =>
    {
      together.SignalAndWait(_limit);
      try {
        pool.Dispose();
      }
      catch (InvalidOperationException) {
        Interlocked.Increment(ref rejected);
      }
    })));

    Assert.Equal(WORKERS + 1, rejected);
    Assert.Equal(WORKERS, pool.LiveThreads);
  }

  [Fact]
  public void An_exception_on_a_worker_reaches_the_caller_and_leaves_the_pool_usable() {
    using var pool = new WorkerPool(WORKERS);
    using var together = new Barrier(WORKERS + 1);
    var failure = new InvalidOperationException("Worker failed.");
    var callerThread = Environment.CurrentManagedThreadId;
    var claimed = 0;

    var thrown = Assert.Throws<InvalidOperationException>(() => pool.TryRun(new Callback(() =>
    {
      together.SignalAndWait(_limit);
      // Exactly one worker fails: the first that claims the failure.
      if (Environment.CurrentManagedThreadId != callerThread &&
          Interlocked.CompareExchange(ref claimed, 1, 0) == 0) {
        throw failure;
      }
    })));

    Assert.Same(failure, thrown);
    Assert.Equal(WORKERS, pool.LiveThreads);
    AssertAllTakePart(pool);
  }

  [Fact]
  public void An_exception_on_the_caller_leaves_the_pool_usable() {
    using var pool = new WorkerPool(WORKERS);
    var failure = new InvalidOperationException("Caller failed.");
    var callerThread = Environment.CurrentManagedThreadId;
    var finished = 0;

    var thrown = Assert.Throws<InvalidOperationException>(() => pool.TryRun(new Callback(() =>
    {
      if (Environment.CurrentManagedThreadId == callerThread) {
        throw failure;
      }

      Interlocked.Increment(ref finished);
    })));

    Assert.Same(failure, thrown);
    // The workers were still waited for.
    Assert.Equal(WORKERS, finished);
    AssertAllTakePart(pool);
  }

  [Fact]
  public void A_runtime_has_no_pool_unless_it_is_given_one() {
    var runtime = CreateRuntime();
    using var world = runtime.CreateWorld();
    Assert.Null(runtime.Workers);
    Assert.Null(world.Workers);
  }

  [Fact]
  public void A_runtime_hands_its_pool_to_the_worlds_it_creates() {
    using var pool = new WorkerPool(1);
    var runtime = new RuntimeBuilder().UseWorkers(pool).Build();
    using var world = runtime.CreateWorld();
    Assert.Same(pool, runtime.Workers);
    Assert.Same(pool, world.Workers);
  }

  [Fact]
  public void The_last_pool_given_to_a_builder_is_the_one_used() {
    using var first = new WorkerPool(0);
    using var second = new WorkerPool(0);
    var runtime = new RuntimeBuilder().UseWorkers(first).UseWorkers(second).Build();
    Assert.Same(second, runtime.Workers);
  }

  [Fact]
  public void A_builder_rejects_a_missing_pool_and_a_pool_given_after_it_was_built() {
    using var pool = new WorkerPool(0);
    var builder = new RuntimeBuilder();
    Assert.Throws<ArgumentNullException>(() => builder.UseWorkers(null!));
    builder.Build();
    Assert.Throws<InvalidOperationException>(() => builder.UseWorkers(pool));
  }

  [Fact]
  public void A_runtime_does_not_dispose_the_pool_it_was_given() {
    using var pool = new WorkerPool(WORKERS);
    var runtime = new RuntimeBuilder().UseWorkers(pool).Build();
    runtime.CreateWorld().Dispose();
    Assert.Equal(WORKERS, pool.LiveThreads);
    AssertAllTakePart(pool);
  }

  [Fact]
  public void Single_threaded_fallback_runs_jobs_inline_without_spawning_threads() {
    Assert.True(WorkerPool.IsMultithreadingSupported);

    using var pool = new WorkerPool(4, true);
    Assert.Equal(0, pool.Workers);
    Assert.Equal(0, pool.LiveThreads);
    Assert.False(pool.TryRun(new Callback(() => { })));

    var values = new int[32];
    new FillJob { Values = values }.Schedule(pool, values.Length, 8).Complete();
    for (var index = 0; index < values.Length; index++) {
      Assert.Equal(index * 2, values[index]);
    }
  }

  private struct FillJob : IJobParallelFor {
    public int[] Values;

    public void Execute(int index)
      => Values[index] = index * 2;
  }

  private static void AssertAllTakePart(WorkerPool pool) {
    using var together = new Barrier(pool.Workers + 1);
    var arrived = 0;
    Assert.True(pool.TryRun(new Callback(() =>
    {
      if (together.SignalAndWait(_limit)) {
        Interlocked.Increment(ref arrived);
      }
    })));
    Assert.Equal(pool.Workers + 1, arrived);
  }

  private sealed class Callback(Action body) : IPoolWork {
    public void Run(int slot)
      => body();
  }

  private sealed class SlotRecorder : IPoolWork {
    internal ConcurrentDictionary<int, int> Slots { get; } = new();

    public void Run(int slot)
      => Slots[slot] = Environment.CurrentManagedThreadId;
  }
}

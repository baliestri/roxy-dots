// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Dispatch;

namespace Roxy.Entities.Tests.Jobs;

public sealed class JobSchedulerTests {
  [Fact]
  public void Scheduled_job_chains_execute_in_dependency_order() {
    using var pool = new WorkerPool(3);
    var log = new List<int>();
    var gate = new object();

    var first = pool.ScheduleSingle(new AppendJob { Gate = gate, Log = log, Value = 1 }, JobRunner.Single<AppendJob>(),
      1, default);
    var second = pool.ScheduleSingle(new AppendJob { Gate = gate, Log = log, Value = 2 }, JobRunner.Single<AppendJob>(),
      1, first);
    var third = pool.ScheduleSingle(new AppendJob { Gate = gate, Log = log, Value = 3 }, JobRunner.Single<AppendJob>(),
      1, second);

    third.Complete();

    Assert.True(first.IsCompleted);
    Assert.True(second.IsCompleted);
    Assert.True(third.IsCompleted);
    Assert.Equal([1, 2, 3], log);
  }

  [Fact]
  public void Combine_dependencies_waits_for_all_parents_before_running_child() {
    using var pool = new WorkerPool(3);
    var flags = new int[3];

    var a = pool.ScheduleSingle(new FlagJob { Flags = flags, Index = 0 }, JobRunner.Single<FlagJob>(), 1, default);
    var b = pool.ScheduleSingle(new FlagJob { Flags = flags, Index = 1 }, JobRunner.Single<FlagJob>(), 1, default);
    var combined = JobHandle.CombineDependencies(a, b, a);
    var child = pool.ScheduleSingle(
      new AssertFlagsJob { Flags = flags, ExpectedSum = 2, TargetIndex = 2 },
      JobRunner.Single<AssertFlagsJob>(),
      1,
      combined);

    child.Complete();

    Assert.Equal([1, 1, 1], flags);
  }

  [Fact]
  public void Faulted_parent_skips_dependents_and_rethrows_on_complete() {
    using var pool = new WorkerPool(2);
    var ran = new int[1];

    var failing = pool.ScheduleSingle(new ThrowJob(), JobRunner.Single<ThrowJob>(), 1, default);
    var dependent =
      pool.ScheduleSingle(new FlagJob { Flags = ran, Index = 0 }, JobRunner.Single<FlagJob>(), 1, failing);

    var error = Assert.Throws<InvalidOperationException>(dependent.Complete);

    Assert.Equal("boom", error.Message);
    Assert.Equal(0, ran[0]);
    Assert.True(failing.IsCompleted);
    Assert.True(dependent.IsCompleted);
  }

  [Fact]
  public void Cross_pool_dependency_completes_cleanly() {
    using var poolA = new WorkerPool(2);
    using var poolB = new WorkerPool(2);
    var values = new int[2];

    var first = poolA.ScheduleSingle(new FlagJob { Flags = values, Index = 0 }, JobRunner.Single<FlagJob>(), 1,
      default);
    var second = poolB.ScheduleSingle(
      new AssertFlagsJob { Flags = values, ExpectedSum = 1, TargetIndex = 1 },
      JobRunner.Single<AssertFlagsJob>(),
      1,
      first);

    second.Complete();

    Assert.Equal([1, 1], values);
  }

  [Fact]
  public async Task Dispose_waits_for_in_flight_jobs_and_rejects_new_schedules() {
    var pool = new WorkerPool(2);
    using var entered = new ManualResetEventSlim(false);
    using var release = new ManualResetEventSlim(false);
    var finished = new int[1];

    var handle = pool.ScheduleSingle(
      new BlockingJob { Entered = entered, Release = release, Finished = finished },
      JobRunner.Single<BlockingJob>(),
      1,
      default);

    Assert.True(entered.Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
    var disposeTask = Task.Run(pool.Dispose, TestContext.Current.CancellationToken);
    await Task.Delay(50, TestContext.Current.CancellationToken);
    Assert.False(disposeTask.IsCompleted);

    release.Set();
    await disposeTask;
    Assert.Equal(1, Volatile.Read(ref finished[0]));
    Assert.True(handle.IsCompleted);

    Assert.Throws<ObjectDisposedException>(() =>
      pool.ScheduleSingle(new FlagJob { Flags = new int[1], Index = 0 }, JobRunner.Single<FlagJob>(), 1, default));
  }

  // A thread that joined a parallel job after its last participant left, and before the job completed, used to
  // complete it a second time and free its node twice: two later jobs then shared a node and a Complete() waited
  // forever. Many short parallel jobs on many workers hit that window within a few thousand rounds.
  [Fact]
  public void Parallel_jobs_racing_to_finish_complete_once() {
    const int ROUNDS = 20_000;
    // Not disposed when the driver stalls: Dispose waits for the jobs in flight, and would hang the run instead of
    // failing this test.
    var pool = new WorkerPool(Math.Max(3, Environment.ProcessorCount - 1));
    var counts = new int[64];
    var completed = new int[1];
    var failure = new Exception?[1];

    var driver = new Thread(state => DriveParallelRounds((WorkerPool)state!, ROUNDS, counts, completed, failure)) {
      IsBackground = true
    };

    driver.Start(pool);

    Assert.True(driver.Join(TimeSpan.FromSeconds(60)), $"Stalled after {Volatile.Read(ref completed[0])} rounds.");
    pool.Dispose();
    Assert.Null(failure[0]);
    Assert.Equal(ROUNDS, completed[0]);
  }

  private static void DriveParallelRounds(WorkerPool pool, int rounds, int[] counts, int[] completed,
    Exception?[] failure) {
    try {
      for (var round = 0; round < rounds; round++) {
        var first = new CountJob { Counts = counts }.Schedule(pool, counts.Length, 1);
        var second = new CountJob { Counts = counts }.Schedule(pool, counts.Length, 1, first);
        var side = new CountJob { Counts = counts }.Schedule(pool, 8, 1);
        JobHandle.CombineDependencies(second, side).Complete();
        Volatile.Write(ref completed[0], round + 1);
      }
    }
    catch (Exception exception) {
      failure[0] = exception;
    }
  }

  private struct CountJob : IJobParallelFor {
    public int[] Counts;

    public void Execute(int index)
      => Interlocked.Increment(ref Counts[index]);
  }

  private struct AppendJob : IJob {
    public object Gate;
    public List<int> Log;
    public int Value;

    public void Execute() {
      lock (Gate) {
        Log.Add(Value);
      }
    }
  }

  private struct FlagJob : IJob {
    public int[] Flags;
    public int Index;

    public void Execute()
      => Volatile.Write(ref Flags[Index], 1);
  }

  private struct AssertFlagsJob : IJob {
    public int[] Flags;
    public int ExpectedSum;
    public int TargetIndex;

    public void Execute() {
      var sum = Volatile.Read(ref Flags[0]) + Volatile.Read(ref Flags[1]);
      if (sum != ExpectedSum) {
        throw new InvalidOperationException($"Expected {ExpectedSum}, saw {sum}.");
      }

      Volatile.Write(ref Flags[TargetIndex], 1);
    }
  }

  private struct ThrowJob : IJob {
    public void Execute()
      => throw new InvalidOperationException("boom");
  }

  private struct BlockingJob : IJob {
    public ManualResetEventSlim Entered;
    public ManualResetEventSlim Release;
    public int[] Finished;

    public void Execute() {
      Entered.Set();
      Release.Wait();
      Volatile.Write(ref Finished[0], 1);
    }
  }
}

// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.Tests.Jobs;

public sealed class JobExtensionsTests {
  [Fact]
  public void Run_executes_all_four_job_contracts_synchronously() {
    var single = new int[1];
    new SetJob { Output = single, Value = 42 }.Run();
    Assert.Equal(42, single[0]);

    var sequential = new int[5];
    new WriteIndexJob { Values = sequential }.Run(sequential.Length);
    Assert.Equal([0, 1, 2, 3, 4], sequential);

    var parallel = new int[5];
    new WriteParallelIndexJob { Values = parallel }.Run(parallel.Length);
    Assert.Equal([0, 1, 2, 3, 4], parallel);

    var batched = new int[5];
    new WriteBatchJob { Values = batched }.Run(batched.Length);
    Assert.Equal([0, 1, 2, 3, 4], batched);
  }

  [Fact]
  public void Schedule_parallel_jobs_cover_every_index_across_batch_sizes() {
    using var pool = new WorkerPool(3);
    var parallel = new int[137];
    var batched = new int[137];

    var h1 = new WriteParallelIndexJob { Values = parallel }.Schedule(pool, parallel.Length, 16);
    var h2 = new WriteBatchJob { Values = batched }.Schedule(pool, batched.Length, 1);
    JobHandle.CombineDependencies(h1, h2).Complete();

    for (var index = 0; index < parallel.Length; index++) {
      Assert.Equal(index, parallel[index]);
      Assert.Equal(index, batched[index]);
    }
  }

  [Fact]
  public void Schedule_with_null_or_zero_worker_pool_runs_inline_after_dependency() {
    using var asyncPool = new WorkerPool(2);
    using var zeroPool = new WorkerPool(0);
    var values = new int[4];

    var first = new SetJob { Output = values, Value = 10 }.Schedule(asyncPool);
    var inlineNull = new AddIndexJob { Values = values, Offset = 1 }.Schedule(null, values.Length, first);
    var inlineZero = new AddIndexJob { Values = values, Offset = 2 }.Schedule(zeroPool, values.Length, inlineNull);

    Assert.True(inlineZero.IsCompleted);
    Assert.Equal([13, 3, 3, 3], values);
  }

  [Fact]
  public void Schedule_on_a_disposed_pool_runs_every_job_kind_inline_after_dependency() {
    var pool = new WorkerPool(2);
    var single = new int[1];
    var parent = new SetJob { Output = single, Value = 5 }.Schedule(pool);
    pool.Dispose();

    var sequential = new int[3];
    var parallel = new int[7];
    var batched = new int[7];
    JobHandle[] handles = [
      new SetJob { Output = single, Value = single[0] + 1 }.Schedule(pool, parent),
      new WriteIndexJob { Values = sequential }.Schedule(pool, sequential.Length, parent),
      new WriteParallelIndexJob { Values = parallel }.Schedule(pool, parallel.Length, 2, parent),
      new WriteBatchJob { Values = batched }.Schedule(pool, batched.Length, 2, parent)
    ];

    Assert.All(handles, handle => Assert.Equal(default, handle));
    Assert.Equal(6, single[0]);
    Assert.Equal([0, 1, 2], sequential);
    Assert.Equal([0, 1, 2, 3, 4, 5, 6], parallel);
    Assert.Equal([0, 1, 2, 3, 4, 5, 6], batched);
  }

  [Fact]
  public void Zero_count_returns_dependency_and_invalid_counts_throw() {
    using var pool = new WorkerPool(2);
    var output = new int[1];
    var parent = new SetJob { Output = output, Value = 9 }.Schedule(pool);

    var zeroFor = new WriteIndexJob { Values = output }.Schedule(pool, 0, parent);
    Assert.Equal(parent, zeroFor);
    zeroFor.Complete();
    Assert.Equal(9, output[0]);

    Assert.Throws<ArgumentOutOfRangeException>(() => new WriteIndexJob { Values = output }.Run(-1));
    Assert.Throws<ArgumentOutOfRangeException>(()
      => new WriteParallelIndexJob { Values = output }.Schedule(pool, 4, 0));
    Assert.Throws<ArgumentOutOfRangeException>(() => new WriteBatchJob { Values = output }.Schedule(pool, 4, -2));
  }

  [Fact]
  public void Parallel_batch_exception_stops_remaining_work_and_skips_dependents() {
    using var pool = new WorkerPool(3);
    var dependentRan = new int[1];

    var failing = new ThrowAtIndexJob { FailIndex = 17 }.Schedule(pool, 200, 4);
    var dependent = new SetJob { Output = dependentRan, Value = 1 }.Schedule(pool, failing);

    var error = Assert.Throws<InvalidOperationException>(dependent.Complete);
    Assert.Equal("bad index 17", error.Message);
    Assert.Equal(0, dependentRan[0]);
  }

  private struct SetJob : IJob {
    public int[] Output;
    public int Value;

    public void Execute()
      => Output[0] = Value;
  }

  private struct WriteIndexJob : IJobFor {
    public int[] Values;

    public void Execute(int index)
      => Values[index] = index;
  }

  private struct AddIndexJob : IJobFor {
    public int[] Values;
    public int Offset;

    public void Execute(int index)
      => Values[index] += Offset;
  }

  private struct WriteParallelIndexJob : IJobParallelFor {
    public int[] Values;

    public void Execute(int index)
      => Values[index] = index;
  }

  private struct WriteBatchJob : IJobParallelForBatch {
    public int[] Values;

    public void Execute(int startIndex, int count) {
      for (var index = 0; index < count; index++) Values[startIndex + index] = startIndex + index;
    }
  }

  private struct ThrowAtIndexJob : IJobParallelFor {
    public int FailIndex;

    public void Execute(int index) {
      if (index == FailIndex) {
        throw new InvalidOperationException($"bad index {index}");
      }
    }
  }
}

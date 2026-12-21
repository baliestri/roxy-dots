// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Tests.Fixtures;

namespace Roxy.Entities.Tests.Jobs;

public sealed class JobAllocationTests {
  [Fact]
  public void Warm_schedule_and_complete_for_all_job_types_allocates_nothing() {
    using var pool = new WorkerPool(3);
    var values = new int[256];

    for (var iteration = 0; iteration < 32; iteration++) RunAll(pool, values);

    var before = AllocationMeasurement.Start();
    for (var iteration = 0; iteration < 32; iteration++) RunAll(pool, values);
    var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

    Assert.Equal(0L, allocated);
  }

  private static void RunAll(WorkerPool pool, int[] values) {
    var h1 = new SingleJob { Values = values }.Schedule(pool);
    var h2 = new SequentialJob { Values = values }.Schedule(pool, values.Length, h1);
    var h3 = new ParallelJob { Values = values }.Schedule(pool, values.Length, 32, h2);
    var h4 = new BatchJob { Values = values }.Schedule(pool, values.Length, 64, h1);
    JobHandle.CombineDependencies(h3, h4).Complete();
  }

  private struct SingleJob : IJob {
    public int[] Values;

    public void Execute()
      => Values[0] = 1;
  }

  private struct SequentialJob : IJobFor {
    public int[] Values;

    public void Execute(int index)
      => Values[index] += 1;
  }

  private struct ParallelJob : IJobParallelFor {
    public int[] Values;

    public void Execute(int index)
      => Values[index] *= 2;
  }

  private struct BatchJob : IJobParallelForBatch {
    public int[] Values;

    public void Execute(int startIndex, int count) {
      for (var index = 0; index < count; index++) Values[startIndex + index] += 3;
    }
  }
}

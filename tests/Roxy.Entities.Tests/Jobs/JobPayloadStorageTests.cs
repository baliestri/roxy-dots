// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Dispatch;

namespace Roxy.Entities.Tests.Jobs;

public sealed class JobPayloadStorageTests {
  [Fact]
  public void Rent_and_release_recycles_slots_without_mixing_payloads() {
    var storage = new JobPayloadStorage<CounterJob>();
    var firstLog = new int[1];
    var secondLog = new int[1];

    var slotA = storage.Rent(new CounterJob { Output = firstLog, Delta = 7 });
    var slotB = storage.Rent(new CounterJob { Output = secondLog, Delta = 11 });

    JobRunner.Single<CounterJob>().ExecuteSingle(storage, slotA, 1);
    JobRunner.Single<CounterJob>().ExecuteSingle(storage, slotB, 1);
    JobRunner.Single<CounterJob>().Release(storage, slotA);

    var recycledSlot = storage.Rent(new CounterJob { Output = firstLog, Delta = 5 });
    JobRunner.Single<CounterJob>().ExecuteSingle(storage, recycledSlot, 1);

    Assert.Equal(slotA, recycledSlot);
    Assert.Equal(12, firstLog[0]);
    Assert.Equal(11, secondLog[0]);
  }

  [Fact]
  public void Runners_execute_for_parallel_for_and_batch_contracts() {
    var storage = new JobPayloadStorage<RangeJob>();
    var values = new int[10];
    var slot = storage.Rent(new RangeJob { Values = values });

    JobRunner.For<RangeJob>().ExecuteSingle(storage, slot, 3);
    JobRunner.ParallelFor<RangeJob>().ExecuteRange(storage, slot, 3, 4);
    JobRunner.ParallelForBatch<RangeJob>().ExecuteRange(storage, slot, 7, 3);
    JobRunner.For<RangeJob>().Release(storage, slot);

    Assert.Equal([1, 1, 1, 2, 2, 2, 2, 3, 3, 3], values);
  }

  private struct CounterJob : IJob {
    public int[] Output;
    public int Delta;

    public void Execute()
      => Output[0] += Delta;
  }

  private struct RangeJob : IJobFor, IJobParallelFor, IJobParallelForBatch {
    public int[] Values;

    void IJobFor.Execute(int index)
      => Values[index] = 1;

    void IJobParallelFor.Execute(int index)
      => Values[index] = 2;

    void IJobParallelForBatch.Execute(int startIndex, int count) {
      for (var index = 0; index < count; index++) Values[startIndex + index] = 3;
    }
  }
}

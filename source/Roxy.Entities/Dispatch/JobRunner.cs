// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.Dispatch;

internal static class JobRunner<TJob> where TJob : struct {
  internal static IJobRunner Single => SingleRunner.Instance;
  internal static IJobRunner For => ForRunner.Instance;
  internal static IJobRunner ParallelFor => ParallelForRunner.Instance;
  internal static IJobRunner ParallelForBatch => ParallelForBatchRunner.Instance;

  private sealed class SingleRunner : IJobRunner {
    internal static SingleRunner Instance { get; } = new();

    public void ExecuteSingle(object storage, int slot, int count)
      => ((IJob)((JobPayloadStorage<TJob>)storage).GetRef(slot)).Execute();

    public void ExecuteRange(object storage, int slot, int start, int count)
      => throw new NotSupportedException();

    public void Release(object storage, int slot)
      => ((JobPayloadStorage<TJob>)storage).Release(slot);
  }

  private sealed class ForRunner : IJobRunner {
    internal static ForRunner Instance { get; } = new();

    public void ExecuteSingle(object storage, int slot, int count) {
      ref var job = ref ((JobPayloadStorage<TJob>)storage).GetRef(slot);
      for (var index = 0; index < count; index++) ((IJobFor)job).Execute(index);
    }

    public void ExecuteRange(object storage, int slot, int start, int count)
      => throw new NotSupportedException();

    public void Release(object storage, int slot)
      => ((JobPayloadStorage<TJob>)storage).Release(slot);
  }

  private sealed class ParallelForRunner : IJobRunner {
    internal static ParallelForRunner Instance { get; } = new();

    public void ExecuteSingle(object storage, int slot, int count)
      => throw new NotSupportedException();

    public void ExecuteRange(object storage, int slot, int start, int count) {
      var job = ((JobPayloadStorage<TJob>)storage).GetRef(slot);
      for (var index = 0; index < count; index++) ((IJobParallelFor)job).Execute(start + index);
    }

    public void Release(object storage, int slot)
      => ((JobPayloadStorage<TJob>)storage).Release(slot);
  }

  private sealed class ParallelForBatchRunner : IJobRunner {
    internal static ParallelForBatchRunner Instance { get; } = new();

    public void ExecuteSingle(object storage, int slot, int count)
      => throw new NotSupportedException();

    public void ExecuteRange(object storage, int slot, int start, int count) {
      var job = ((JobPayloadStorage<TJob>)storage).GetRef(slot);
      ((IJobParallelForBatch)job).Execute(start, count);
    }

    public void Release(object storage, int slot)
      => ((JobPayloadStorage<TJob>)storage).Release(slot);
  }
}

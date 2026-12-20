// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.Dispatch;

internal static class JobRunner {
  internal static IJobRunner Single<TJob>() where TJob : struct, IJob
    => SingleRunner<TJob>.Instance;

  internal static IJobRunner For<TJob>() where TJob : struct, IJobFor
    => ForRunner<TJob>.Instance;

  internal static IJobRunner ParallelFor<TJob>() where TJob : struct, IJobParallelFor
    => ParallelForRunner<TJob>.Instance;

  internal static IJobRunner ParallelForBatch<TJob>() where TJob : struct, IJobParallelForBatch
    => ParallelForBatchRunner<TJob>.Instance;

  private sealed class SingleRunner<TJob> : IJobRunner where TJob : struct, IJob {
    internal static SingleRunner<TJob> Instance { get; } = new();

    public void ExecuteSingle(object storage, int slot, int count)
      => ((JobPayloadStorage<TJob>)storage).GetRef(slot).Execute();

    public void ExecuteRange(object storage, int slot, int start, int count)
      => throw new NotSupportedException();

    public void Release(object storage, int slot)
      => ((JobPayloadStorage<TJob>)storage).Release(slot);
  }

  private sealed class ForRunner<TJob> : IJobRunner where TJob : struct, IJobFor {
    internal static ForRunner<TJob> Instance { get; } = new();

    public void ExecuteSingle(object storage, int slot, int count) {
      ref var job = ref ((JobPayloadStorage<TJob>)storage).GetRef(slot);
      for (var index = 0; index < count; index++) job.Execute(index);
    }

    public void ExecuteRange(object storage, int slot, int start, int count)
      => throw new NotSupportedException();

    public void Release(object storage, int slot)
      => ((JobPayloadStorage<TJob>)storage).Release(slot);
  }

  private sealed class ParallelForRunner<TJob> : IJobRunner where TJob : struct, IJobParallelFor {
    internal static ParallelForRunner<TJob> Instance { get; } = new();

    public void ExecuteSingle(object storage, int slot, int count)
      => throw new NotSupportedException();

    public void ExecuteRange(object storage, int slot, int start, int count) {
      var job = ((JobPayloadStorage<TJob>)storage).GetRef(slot);
      for (var index = 0; index < count; index++) job.Execute(start + index);
    }

    public void Release(object storage, int slot)
      => ((JobPayloadStorage<TJob>)storage).Release(slot);
  }

  private sealed class ParallelForBatchRunner<TJob> : IJobRunner where TJob : struct, IJobParallelForBatch {
    internal static ParallelForBatchRunner<TJob> Instance { get; } = new();

    public void ExecuteSingle(object storage, int slot, int count)
      => throw new NotSupportedException();

    public void ExecuteRange(object storage, int slot, int start, int count) {
      var job = ((JobPayloadStorage<TJob>)storage).GetRef(slot);
      job.Execute(start, count);
    }

    public void Release(object storage, int slot)
      => ((JobPayloadStorage<TJob>)storage).Release(slot);
  }
}

// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Dispatch;

namespace Roxy.Entities;

/// <summary>Extension methods for running and scheduling <see cref="IJobParallelForBatch" /> instances.</summary>
public static class JobParallelForBatchExtensions {
  /// <summary>Executes <paramref name="job" /> over a single batch <c>(0, count)</c> on the calling thread.</summary>
  public static void Run<TJob>(this TJob job, int count) where TJob : struct, IJobParallelForBatch {
    ArgumentOutOfRangeException.ThrowIfNegative(count);
    if (count > 0) {
      job.Execute(0, count);
    }
  }

  /// <summary>Schedules <paramref name="job" /> in parallel contiguous batches across <c>0..count - 1</c>.</summary>
  public static JobHandle Schedule<TJob>(this TJob job, WorkerPool? workers, int count, int batchCount,
    JobHandle dependsOn = default) where TJob : struct, IJobParallelForBatch {
    ArgumentOutOfRangeException.ThrowIfNegative(count);
    if (count == 0) {
      return dependsOn;
    }

    ArgumentOutOfRangeException.ThrowIfNegativeOrZero(batchCount);
    if (workers is { Workers: > 0 } &&
        workers.TryScheduleParallel(in job, JobRunner.ParallelForBatch<TJob>(), count, batchCount, dependsOn,
          out var handle)) {
      return handle;
    }

    // No workers, or a disposed pool: the job runs on the calling thread, as other work asked of such a pool does.
    dependsOn.Complete();
    job.Execute(0, count);
    return default;
  }
}

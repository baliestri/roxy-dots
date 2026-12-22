// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Dispatch;

namespace Roxy.Entities;

/// <summary>Extension methods for running and scheduling <see cref="IJobParallelFor" /> instances.</summary>
public static class JobParallelForExtensions {
  /// <summary>Executes <paramref name="job" /> across <c>0..count - 1</c> on the calling thread.</summary>
  public static void Run<TJob>(this TJob job, int count) where TJob : struct, IJobParallelFor {
    ArgumentOutOfRangeException.ThrowIfNegative(count);
    for (var index = 0; index < count; index++) job.Execute(index);
  }

  /// <summary>Schedules <paramref name="job" /> in parallel batches across <c>0..count - 1</c>.</summary>
  public static JobHandle Schedule<TJob>(this TJob job, WorkerPool? workers, int count, int batchCount,
    JobHandle dependsOn = default) where TJob : struct, IJobParallelFor {
    ArgumentOutOfRangeException.ThrowIfNegative(count);
    if (count == 0) {
      return dependsOn;
    }

    ArgumentOutOfRangeException.ThrowIfNegativeOrZero(batchCount);
    if (workers is { Workers: > 0 } &&
        workers.TryScheduleParallel(in job, JobRunner.ParallelFor<TJob>(), count, batchCount, dependsOn,
          out var handle)) {
      return handle;
    }

    // No workers, or a disposed pool: the job runs on the calling thread, as other work asked of such a pool does.
    dependsOn.Complete();
    for (var index = 0; index < count; index++) job.Execute(index);
    return default;
  }
}

// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Dispatch;

namespace Roxy.Entities;

/// <summary>Extension methods for running and scheduling <see cref="IJob" /> instances.</summary>
public static class JobExtensions {
  /// <summary>Executes <paramref name="job" /> synchronously on the calling thread.</summary>
  public static void Run<TJob>(this TJob job) where TJob : struct, IJob
    => job.Execute();

  /// <summary>Schedules <paramref name="job" /> to execute after <paramref name="dependsOn" /> completes.</summary>
  public static JobHandle Schedule<TJob>(this TJob job, WorkerPool? workers, JobHandle dependsOn = default)
    where TJob : struct, IJob {
    if (workers is { Workers: > 0 } &&
        workers.TryScheduleSingle(in job, JobRunner.Single<TJob>(), 1, dependsOn, out var handle)) {
      return handle;
    }

    // No workers, or a disposed pool: the job runs on the calling thread, as other work asked of such a pool does.
    dependsOn.Complete();
    job.Execute();
    return default;
  }
}

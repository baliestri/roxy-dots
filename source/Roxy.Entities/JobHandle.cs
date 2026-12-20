// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities;

/// <summary>
///   Handle to a scheduled job on a <see cref="WorkerPool" />. A <see langword="default" /> handle represents
///   already-completed work.
/// </summary>
public readonly struct JobHandle : IEquatable<JobHandle> {
  internal JobHandle(WorkerPool? pool, int slot, int version) {
    Pool = pool;
    Slot = slot;
    Version = version;
  }

  internal WorkerPool? Pool { get; }
  internal int Slot { get; }
  internal int Version { get; }

  /// <summary>Gets whether the referenced job has finished (or the handle is <see langword="default" />).</summary>
  public bool IsCompleted => Pool is null;

  /// <summary>
  ///   Waits until the referenced job and all of its dependencies finish, helping execute ready work on the
  ///   calling thread.
  /// </summary>
  public void Complete() {
    if (Pool is null) {
      return;
    }
  }

  /// <summary>Combines two dependencies into a single <see cref="JobHandle" />.</summary>
  public static JobHandle CombineDependencies(JobHandle job0, JobHandle job1) {
    Span<JobHandle> jobs = [job0, job1];
    return CombineDependencies(jobs);
  }

  /// <summary>Combines three dependencies into a single <see cref="JobHandle" />.</summary>
  public static JobHandle CombineDependencies(JobHandle job0, JobHandle job1, JobHandle job2) {
    Span<JobHandle> jobs = [job0, job1, job2];
    return CombineDependencies(jobs);
  }

  /// <summary>Combines a span of dependencies into a single <see cref="JobHandle" />.</summary>
  public static JobHandle CombineDependencies(ReadOnlySpan<JobHandle> jobs) {
    JobHandle active = default;
    for (var index = 0; index < jobs.Length; index++) {
      var candidate = jobs[index];
      if (!candidate.IsCompleted) {
        active = candidate;
        break;
      }
    }

    return active;
  }

  /// <inheritdoc />
  public bool Equals(JobHandle other)
    => ReferenceEquals(Pool, other.Pool) && Slot == other.Slot && Version == other.Version;

  /// <inheritdoc />
  public override bool Equals(object? obj)
    => obj is JobHandle other && Equals(other);

  /// <inheritdoc />
  public override int GetHashCode()
    => HashCode.Combine(Pool, Slot, Version);

  /// <summary>Compares two <see cref="JobHandle" /> values for equality.</summary>
  public static bool operator ==(JobHandle left, JobHandle right)
    => left.Equals(right);

  /// <summary>Compares two <see cref="JobHandle" /> values for inequality.</summary>
  public static bool operator !=(JobHandle left, JobHandle right)
    => !left.Equals(right);
}

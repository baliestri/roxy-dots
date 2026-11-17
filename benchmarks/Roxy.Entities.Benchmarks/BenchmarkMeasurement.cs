// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics;

namespace Roxy.Entities.Benchmarks;

/// <summary>
///   Times only the body. Reset runs before every warmup and sample, checksum and observe run after the interval, and
///   results are formatted once all samples are stored.
/// </summary>
internal static class BenchmarkMeasurement {
  private const int WARMUPS = 3;

  internal static void Run(string name, int operations, int samples, Action reset, Action body,
    Func<long> checksum, long expectedChecksum, Action observe) {
    ArgumentOutOfRangeException.ThrowIfNegativeOrZero(operations);
    ArgumentOutOfRangeException.ThrowIfNegativeOrZero(samples);
    for (var warmup = 0; warmup < WARMUPS; warmup++) {
      reset();
      body();
      Verify(name, checksum(), expectedChecksum, "warmup");
    }

    var nanoseconds = new double[samples];
    var managedBytes = new long[samples];
    for (var sample = 0; sample < samples; sample++) {
      reset();
      var bytesBefore = GC.GetAllocatedBytesForCurrentThread();
      var started = Stopwatch.GetTimestamp();
      body();
      var elapsed = Stopwatch.GetTimestamp() - started;
      managedBytes[sample] = GC.GetAllocatedBytesForCurrentThread() - bytesBefore;
      nanoseconds[sample] = elapsed * (1_000_000_000d / Stopwatch.Frequency) / operations;
      Verify(name, checksum(), expectedChecksum, "sample");
      observe();
    }

    Report(name, operations, expectedChecksum, nanoseconds, managedBytes);
  }

  private static void Verify(string name, long actual, long expected, string phase) {
    if (actual != expected) {
      throw new InvalidOperationException(FormattableString.Invariant(
        $"{name}: {phase} checksum {actual} differs from expected {expected}."));
    }
  }

  private static void Report(string name, int operations, long checksum, double[] nanoseconds, long[] managedBytes) {
    var samples = nanoseconds.Length;
    // Managed bytes are reported per sample in their original order; only the times are sorted.
    var sorted = (double[])nanoseconds.Clone();
    Array.Sort(sorted);
    var median = samples % 2 == 1
      ? sorted[samples / 2]
      : (sorted[samples / 2 - 1] + sorted[samples / 2]) / 2;
    Console.WriteLine(FormattableString.Invariant(
      $"{name}: ops={operations}; min={sorted[0]:F2}; median={median:F2}; max={sorted[^1]:F2} ns/op; checksum={checksum}"));
    for (var sample = 0; sample < samples; sample++)
      Console.WriteLine(FormattableString.Invariant(
        $"  sample={sample}; time={nanoseconds[sample]:F2} ns/op; managed={managedBytes[sample] / (double)operations:F2} B/op"));
  }

  /// <summary>
  ///   Captures World snapshots into preallocated buffers: <see cref="Before" /> belongs in reset, right before the body,
  ///   and <see cref="After" /> in observe, so growth during reset is never attributed to the body.
  /// </summary>
  internal sealed class WorldObserver(World world, int samples) {
    private readonly WorldStatistics[] _after = new WorldStatistics[samples];
    private readonly WorldStatistics[] _before = new WorldStatistics[samples];
    private int _index;
    private WorldStatistics _pending;

    internal void Before()
      => _pending = world.GetStatistics();

    internal void After() {
      _before[_index] = _pending;
      _after[_index] = world.GetStatistics();
      _index++;
    }

    internal void Report() {
      for (var sample = 0; sample < _index; sample++) {
        var before = _before[sample];
        var after = _after[sample];
        Console.WriteLine(FormattableString.Invariant(
          $"  sample={sample}; payload growth={after.GrowthEvents - before.GrowthEvents}; chunks={after.ChunkCount}; active native={after.ActivePayloadBytes} B; peak native={after.PeakPayloadBytes} B"));
      }
    }
  }
}

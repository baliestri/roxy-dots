// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under zlib license.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using static Roxy.Entities.Benchmarks.BenchmarkSystems;

namespace Roxy.Entities.Benchmarks;

/// <summary>
///   Runs the same per-row work as <c>runner/sequential</c> through a parallel runner, in three ways over equal
///   data: the plain runner as the reference, the parallel runner without workers, which shows what it costs when
///   it runs on the calling thread alone, and the parallel runner with one worker per remaining logical processor.
/// </summary>
internal static class ParallelBenchmarks {
  internal static void Run(bool quick) {
    int[] sizes = quick ? [100_000] : [1025, 10_000, 100_000, 1_000_000];
    var samples = Program.Samples(quick);
    var workers = Math.Max(1, Environment.ProcessorCount - 1);
    using var pool = new WorkerPool(workers);
    foreach (var size in sizes) RunParallel(size, samples, pool);
  }

  [SuppressMessage("ReSharper", "AccessToDisposedClosure",
    Justification =
      "BenchmarkMeasurement.Run invokes the delegates synchronously and returns before the Worlds are disposed.")]
  private static void RunParallel(int size, int samples, WorkerPool pool) {
    var passes = Math.Clamp(2_000_000 / size, 4, 200_000);
    using var alone = BenchmarkComponents.CreateRuntime().CreateWorld();
    using var shared = BenchmarkComponents.CreateRuntime(pool).CreateWorld();
    QueryBenchmarks.Populate(alone, size);
    QueryBenchmarks.Populate(shared, size);
    var aloneUpdate = alone.Query().Write<BenchmarkComponents.Position>().Read<BenchmarkComponents.Velocity>()
      .Prepare();
    var sharedUpdate = shared.Query().Write<BenchmarkComponents.Position>().Read<BenchmarkComponents.Velocity>()
      .Prepare();
    var aloneRead = alone.Query().Read<BenchmarkComponents.Position>().Prepare();
    var sharedRead = shared.Query().Read<BenchmarkComponents.Position>().Prepare();
    var reference = MoveSystem.Prepare(alone);
    var withoutWorkers = MoveParallelSystem.Prepare(alone);
    var withWorkers = MoveParallelSystem.Prepare(shared);
    var expected = passes * QueryBenchmarks.SumVelocityX(size);
    var resetAlone = () => QueryBenchmarks.ResetPositions(aloneUpdate);
    var checksumAlone = () => QueryBenchmarks.ChecksumQuery(aloneRead);
    (string Name, Action Reset, Action Body, Func<long> Checksum)[] variants = [
      ("runner/parallel-reference", resetAlone, () => ReferencePasses(reference, passes), checksumAlone),
      ("runner/parallel workers=0", resetAlone, () => ParallelPasses(withoutWorkers, passes), checksumAlone),
      (FormattableString.Invariant($"runner/parallel workers={pool.Workers}"),
        () => QueryBenchmarks.ResetPositions(sharedUpdate), () => ParallelPasses(withWorkers, passes),
        () => QueryBenchmarks.ChecksumQuery(sharedRead))
    ];
    // Equivalence gate: identical data and passes must produce identical results before any timing is trusted.
    foreach (var variant in variants) {
      variant.Reset();
      variant.Body();
      if (variant.Checksum() != expected) {
        throw new InvalidOperationException(FormattableString.Invariant(
          $"n={size}: {variant.Name} checksum {variant.Checksum()} differs from {expected}."));
      }
    }

    foreach (var variant in variants)
      BenchmarkMeasurement.Run(FormattableString.Invariant($"{variant.Name} n={size} passes={passes}"),
        size * passes, samples, variant.Reset, variant.Body, variant.Checksum, expected, static () => { });

    Console.WriteLine(FormattableString.Invariant($"  chunks={shared.GetStatistics().ChunkCount}"));
  }

  private static void ReferencePasses(MoveSystem.Runner runner, int passes) {
    for (var pass = 0; pass < passes; pass++) runner.Run(default);
  }

  private static void ParallelPasses(MoveParallelSystem.Runner runner, int passes) {
    for (var pass = 0; pass < passes; pass++) runner.Run(default);
  }
}

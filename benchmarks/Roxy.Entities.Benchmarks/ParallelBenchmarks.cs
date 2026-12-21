// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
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

    int[] recordings = quick ? [100_000] : [10_000, 100_000, 1_000_000];
    foreach (var size in recordings) RunRecording(size, samples, pool);
  }

  /// <summary>
  ///   One command with a value recorded for every row, in three ways: a sequential system as the reference, the
  ///   parallel one without workers, which shows what recording through a buffer of the thread and handing the
  ///   commands over costs, and the parallel one with workers. Every pass starts from an empty buffer that
  ///   already has the capacity, so no pass pays for growth.
  /// </summary>
  [SuppressMessage("ReSharper", "AccessToDisposedClosure",
    Justification =
      "BenchmarkMeasurement.Run invokes the delegates synchronously and returns before anything is disposed.")]
  private static void RunRecording(int size, int samples, WorkerPool pool) {
    var passes = Math.Clamp(1_000_000 / size, 2, 100);
    using var alone = BenchmarkComponents.CreateRuntime().CreateWorld();
    using var shared = BenchmarkComponents.CreateRuntime(pool).CreateWorld();
    QueryBenchmarks.Populate(alone, size);
    QueryBenchmarks.Populate(shared, size);
    var payload = size * Unsafe.SizeOf<BenchmarkComponents.Position>();
    using var aloneCommands = alone.CreateCommandBuffer(size, payload);
    using var sharedCommands = shared.CreateCommandBuffer(size, payload);
    var reference = MarkSystem.Prepare(alone);
    var withoutWorkers = MarkParallelSystem.Prepare(alone);
    var withWorkers = MarkParallelSystem.Prepare(shared);
    (string Name, CommandBuffer Commands, Action Body)[] variants = [
      ("runner/record-reference", aloneCommands, () => ReferenceRecording(reference, aloneCommands, passes)),
      ("runner/record-parallel workers=0", aloneCommands,
        () => ParallelRecording(withoutWorkers, aloneCommands, passes)),
      (FormattableString.Invariant($"runner/record-parallel workers={pool.Workers}"), sharedCommands,
        () => ParallelRecording(withWorkers, sharedCommands, passes))
    ];
    foreach (var variant in variants) {
      var commands = variant.Commands;
      BenchmarkMeasurement.Run(FormattableString.Invariant($"{variant.Name} n={size} passes={passes}"),
        size * passes, samples, commands.Reset, variant.Body, () => commands.GetStatistics().Count, size,
        static () => { });
    }
  }

  private static void ReferenceRecording(MarkSystem.Runner runner, CommandBuffer commands, int passes) {
    for (var pass = 0; pass < passes; pass++) {
      commands.Reset();
      runner.Run(default, commands);
    }
  }

  private static void ParallelRecording(MarkParallelSystem.Runner runner, CommandBuffer commands, int passes) {
    for (var pass = 0; pass < passes; pass++) {
      commands.Reset();
      runner.Run(default, commands);
    }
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

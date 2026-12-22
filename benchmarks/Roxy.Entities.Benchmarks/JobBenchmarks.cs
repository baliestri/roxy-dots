// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using Roxy.Entities.Collections;

namespace Roxy.Entities.Benchmarks;

/// <summary>
///   The cost of a job on its own, and parallel jobs against a plain loop over the same data. Jobs work apart from
///   any World, so these scenarios share no state with the others.
/// </summary>
internal static class JobBenchmarks {
  private const int BATCH_COUNT = 4096;

  internal static void Run(bool quick) {
    var samples = Program.Samples(quick);
    var workers = Math.Max(1, Environment.ProcessorCount - 1);
    using var pool = new WorkerPool(workers);
    RunSingle(quick ? 1000 : 10_000, samples, pool);

    int[] sizes = quick ? [100_000] : [10_000, 100_000, 1_000_000];
    foreach (var size in sizes) RunParallelFor(size, samples, pool);
  }

  /// <summary>
  ///   One job that adds one to a counter, in four ways: run on the calling thread as the reference, scheduled and
  ///   completed one at a time without workers and with workers, which is the round trip of a single job, and
  ///   scheduled as a chain where each job depends on the previous one and only the last is completed.
  /// </summary>
  [SuppressMessage("ReSharper", "AccessToDisposedClosure",
    Justification =
      "BenchmarkMeasurement.Run invokes the delegates synchronously and returns before the counter is disposed.")]
  private static void RunSingle(int jobs, int samples, WorkerPool pool) {
    using var counter = new NativeArray<long>(1);
    var job = new CountJob { Counter = counter };
    (string Name, Action Body)[] variants = [
      ("job/single-run", () => RunEach(job, jobs)),
      ("job/single-schedule-complete workers=0", () => ScheduleEach(job, null, jobs)),
      (FormattableString.Invariant($"job/single-schedule-complete workers={pool.Workers}"),
        () => ScheduleEach(job, pool, jobs)),
      (FormattableString.Invariant($"job/single-chain workers={pool.Workers}"), () => ScheduleChain(job, pool, jobs))
    ];
    foreach (var variant in variants)
      BenchmarkMeasurement.Run(FormattableString.Invariant($"{variant.Name} jobs={jobs}"), jobs, samples,
        counter.Clear, variant.Body, () => counter[0], jobs, static () => { });
  }

  private static void RunEach(CountJob job, int jobs) {
    for (var index = 0; index < jobs; index++) job.Run();
  }

  private static void ScheduleEach(CountJob job, WorkerPool? pool, int jobs) {
    for (var index = 0; index < jobs; index++) job.Schedule(pool).Complete();
  }

  private static void ScheduleChain(CountJob job, WorkerPool pool, int jobs) {
    var handle = default(JobHandle);
    for (var index = 0; index < jobs; index++) handle = job.Schedule(pool, handle);
    handle.Complete();
  }

  /// <summary>
  ///   The same per-element work in four ways over equal data: a loop over spans as the reference, a parallel-for
  ///   job without workers, which shows what calling <c>Execute</c> once per index costs on the calling thread, and
  ///   a parallel-for job and a batch job with workers. Every job is completed before the body returns.
  /// </summary>
  [SuppressMessage("ReSharper", "AccessToDisposedClosure",
    Justification =
      "BenchmarkMeasurement.Run invokes the delegates synchronously and returns before the arrays are disposed.")]
  private static void RunParallelFor(int size, int samples, WorkerPool pool) {
    var passes = Math.Clamp(2_000_000 / size, 2, 200);
    using var input = new NativeArray<int>(size);
    using var output = new NativeArray<int>(size);
    for (var index = 0; index < size; index++) input[index] = index % 1000;

    var expected = 2 * Checksum(input) + size;
    var perIndex = new TransformJob { Input = input, Output = output };
    var perBatch = new TransformBatchJob { Input = input, Output = output };
    (string Name, Action Body)[] variants = [
      ("job/parallel-reference", () => ReferencePasses(input, output, passes)),
      ("job/parallel-for workers=0", () => PerIndexPasses(perIndex, null, size, passes)),
      (FormattableString.Invariant($"job/parallel-for workers={pool.Workers} batch={BATCH_COUNT}"),
        () => PerIndexPasses(perIndex, pool, size, passes)),
      (FormattableString.Invariant($"job/parallel-for-batch workers={pool.Workers} batch={BATCH_COUNT}"),
        () => PerBatchPasses(perBatch, pool, size, passes))
    ];
    // Equivalence gate: identical data and passes must produce identical results before any timing is trusted.
    foreach (var variant in variants) {
      output.Clear();
      variant.Body();
      var actual = Checksum(output);
      if (actual != expected) {
        throw new InvalidOperationException(FormattableString.Invariant(
          $"n={size}: {variant.Name} checksum {actual} differs from {expected}."));
      }
    }

    foreach (var variant in variants)
      BenchmarkMeasurement.Run(FormattableString.Invariant($"{variant.Name} n={size} passes={passes}"),
        size * passes, samples, output.Clear, variant.Body, () => Checksum(output), expected,
        static () => { });
  }

  /// <summary>Sums the elements of <paramref name="values" />.</summary>
  private static long Checksum(NativeArray<int> values) {
    long sum = 0;
    foreach (var value in values.AsReadOnlySpan()) sum += value;
    return sum;
  }

  private static void ReferencePasses(NativeArray<int> input, NativeArray<int> output, int passes) {
    for (var pass = 0; pass < passes; pass++) Transform(input.AsReadOnlySpan(), output.AsSpan());
  }

  private static void PerIndexPasses(TransformJob job, WorkerPool? pool, int size, int passes) {
    for (var pass = 0; pass < passes; pass++) job.Schedule(pool, size, BATCH_COUNT).Complete();
  }

  private static void PerBatchPasses(TransformBatchJob job, WorkerPool pool, int size, int passes) {
    for (var pass = 0; pass < passes; pass++) job.Schedule(pool, size, BATCH_COUNT).Complete();
  }

  /// <summary>Doubles each input and adds one, so the output sums to twice the input plus its length.</summary>
  private static void Transform(ReadOnlySpan<int> input, Span<int> output) {
    for (var index = 0; index < input.Length; index++) output[index] = input[index] * 2 + 1;
  }

  [StructLayout(LayoutKind.Auto)]
  private struct CountJob : IJob {
    public NativeArray<long> Counter;

    public readonly void Execute()
      => Counter[0]++;
  }

  [StructLayout(LayoutKind.Auto)]
  private struct TransformJob : IJobParallelFor {
    public NativeArray<int> Input;
    public NativeArray<int> Output;

    public readonly void Execute(int index)
      => Output[index] = Input[index] * 2 + 1;
  }

  [StructLayout(LayoutKind.Auto)]
  private struct TransformBatchJob : IJobParallelForBatch {
    public NativeArray<int> Input;
    public NativeArray<int> Output;

    public readonly void Execute(int startIndex, int count)
      => Transform(Input.AsReadOnlySpan().Slice(startIndex, count), Output.AsSpan().Slice(startIndex, count));
  }
}

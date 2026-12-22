// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using Roxy.Entities.Serialization;

namespace Roxy.Entities.Benchmarks;

/// <summary>
///   Writing a World of Position + Velocity entities into a reused buffer, and restoring it into a new, empty World.
///   Operations are entities, so both read as a cost per entity.
/// </summary>
internal static class SnapshotBenchmarks {
  internal static void Run(bool quick) {
    int[] sizes = quick ? [1025] : [1025, 100_000, 1_000_000];
    var samples = Program.Samples(quick);
    foreach (var size in sizes) RunSnapshot(size, samples);
  }

  [SuppressMessage("ReSharper", "AccessToDisposedClosure",
    Justification =
      "BenchmarkMeasurement.Run invokes the delegates synchronously and returns before the Worlds are disposed.")]
  private static void RunSnapshot(int size, int samples) {
    var runtime = BenchmarkComponents.CreateRuntime();
    using var source = runtime.CreateWorld();
    QueryBenchmarks.Populate(source, size);
    var buffer = new ArrayBufferWriter<byte>();
    WorldSnapshot.Write(source, buffer);
    var bytes = buffer.WrittenCount;

    BenchmarkMeasurement.Run(FormattableString.Invariant($"snapshot/write n={size}"), size, samples, buffer.Clear,
      () => WorldSnapshot.Write(source, buffer), () => buffer.WrittenCount, bytes, static () => { });

    var snapshot = buffer.WrittenMemory;
    var target = runtime.CreateWorld();
    try {
      // The previous target is disposed and a new, empty one created outside the interval.
      BenchmarkMeasurement.Run(FormattableString.Invariant($"snapshot/read n={size}"), size, samples, () =>
      {
        target.Dispose();
        target = runtime.CreateWorld();
      }, () => WorldSnapshot.Read(target, snapshot.Span), () => target.EntityCount, size, static () => { });
    }
    finally {
      target.Dispose();
    }

    Console.WriteLine(FormattableString.Invariant(
      $"  snapshot bytes={bytes}; bytes/entity={bytes / (double)size:F2}; chunks={source.GetStatistics().ChunkCount}"));
  }
}

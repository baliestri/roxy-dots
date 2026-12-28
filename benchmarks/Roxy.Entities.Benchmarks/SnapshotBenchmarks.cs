// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Runtime.InteropServices;
using Roxy.Entities.Serialization;

namespace Roxy.Entities.Benchmarks;

/// <summary>
///   Writing a World of Position + Velocity entities into a reused buffer, and restoring it into a new, empty World.
///   The same snapshot is also restored with its Velocity converted, into a type of the same size and into a larger one
///   that splits the chunks. Operations are entities, so all read as a cost per entity.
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
    MeasureRead("snapshot/read", runtime, snapshot, size, samples);
    MeasureRead("snapshot/read-converted", CreateMigratingRuntime<OldVelocity, BenchmarkComponents.Velocity>(),
      snapshot, size, samples);
    MeasureRead("snapshot/read-converted-split", CreateMigratingRuntime<OldMotion, Motion>(), snapshot, size, samples);

    Console.WriteLine(FormattableString.Invariant(
      $"  snapshot bytes={bytes}; bytes/entity={bytes / (double)size:F2}; chunks={source.GetStatistics().ChunkCount}"));
  }

  [SuppressMessage("ReSharper", "AccessToDisposedClosure",
    Justification =
      "BenchmarkMeasurement.Run invokes the delegates synchronously and returns before the World is disposed.")]
  private static void MeasureRead(string name, Runtime runtime, ReadOnlyMemory<byte> snapshot, int size, int samples) {
    var target = runtime.CreateWorld();
    try {
      // The previous target is disposed and a new, empty one created outside the interval.
      BenchmarkMeasurement.Run(FormattableString.Invariant($"{name} n={size}"), size, samples, () =>
      {
        target.Dispose();
        target = runtime.CreateWorld();
      }, () => WorldSnapshot.Read(target, snapshot.Span), () => target.EntityCount, size, static () => { });
    }
    finally {
      target.Dispose();
    }
  }

  // The benchmark components have no layout hash, so the old Velocity is found by its name and size.
  private static Runtime CreateMigratingRuntime<TOld, TCurrent>()
    where TOld : unmanaged, IMigratesTo<TCurrent> where TCurrent : unmanaged, IComponent
    => new RuntimeBuilder()
      .RegisterComponent<BenchmarkComponents.Position>(nameof(BenchmarkComponents.Position))
      .RegisterComponent<TCurrent>("Current")
      .MigrateComponent<TOld, TCurrent>(nameof(BenchmarkComponents.Velocity), 0)
      .Build();

  /// <summary>Twice as large as the Velocity it comes from, so fewer rows fit in a chunk.</summary>
  [Component]
  [StructLayout(LayoutKind.Sequential)]
  private struct Motion : IComponent {
    public Vector3 Value;
    public Vector3 Previous;
  }

#pragma warning disable CS0649 // Only a restore fills these fields, from the bytes of the snapshot.
  private struct OldVelocity : IMigratesTo<BenchmarkComponents.Velocity> {
    public Vector3 Value;

    public readonly BenchmarkComponents.Velocity Migrate()
      => new(Value);
  }

  private struct OldMotion : IMigratesTo<Motion> {
    public Vector3 Value;

    public readonly Motion Migrate()
      => new() { Value = Value, Previous = Value };
  }
#pragma warning restore CS0649
}

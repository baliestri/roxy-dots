// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using static Roxy.Entities.Benchmarks.BenchmarkSystems;

namespace Roxy.Entities.Benchmarks;

/// <summary>
///   Runs the same three systems through a schedule and by calling their runners by hand. Both do the same work
///   over the same data, so the difference is what the schedule adds per system: the check for active access, the
///   reset of the group buffer, and one interface call.
/// </summary>
internal static class ScheduleBenchmarks {
  private const int SYSTEMS = 3;

  internal static void Run(bool quick) {
    int[] sizes = quick ? [1025] : [1, 1025];
    var samples = Program.Samples(quick);
    foreach (var size in sizes) RunSystems(size, samples);
  }

  [SuppressMessage("ReSharper", "AccessToDisposedClosure",
    Justification =
      "BenchmarkMeasurement.Run invokes the delegates synchronously and returns before the World is disposed.")]
  private static void RunSystems(int size, int samples) {
    var passes = Math.Clamp(2_000_000 / (size * SYSTEMS), 4, 200_000);
    using var world = BenchmarkComponents.CreateRuntime().CreateWorld();
    QueryBenchmarks.Populate(world, size);
    var update = world.Query().Write<BenchmarkComponents.Position>().Read<BenchmarkComponents.Velocity>().Prepare();
    var read = world.Query().Read<BenchmarkComponents.Position>().Prepare();
    // The same system three times in one group, against three runners called in sequence.
    using var schedule = world.Schedule()
      .Group("Move", static group => group.Add<MoveSystem>().Add<MoveSystem>().Add<MoveSystem>())
      .Build();
    MoveSystem.Runner[] runners = [MoveSystem.Prepare(world), MoveSystem.Prepare(world), MoveSystem.Prepare(world)];
    var expected = (long)passes * SYSTEMS * QueryBenchmarks.SumVelocityX(size);
    var reset = () => QueryBenchmarks.ResetPositions(update);
    var checksum = () => QueryBenchmarks.ChecksumQuery(read);
    (string Name, Action Body)[] variants = [
      ("manual-runners", () => ManualPasses(runners, passes)),
      ("schedule", () => SchedulePasses(schedule, passes))
    ];
    // Equivalence gate: both variants must produce the same result before any timing is trusted.
    foreach (var variant in variants) {
      reset();
      variant.Body();
      if (checksum() != expected) {
        throw new InvalidOperationException(FormattableString.Invariant(
          $"n={size}: {variant.Name} checksum {checksum()} differs from {expected}."));
      }
    }

    foreach (var variant in variants)
      BenchmarkMeasurement.Run(
        FormattableString.Invariant($"{variant.Name}/3-systems n={size} passes={passes}"),
        size * passes * SYSTEMS, samples, reset, variant.Body, checksum, expected, static () => { });
  }

  private static void ManualPasses(MoveSystem.Runner[] runners, int passes) {
    for (var pass = 0; pass < passes; pass++)
      foreach (var runner in runners)
        runner.Run(default);
  }

  private static void SchedulePasses(Schedule schedule, int passes) {
    for (var pass = 0; pass < passes; pass++) schedule.Run();
  }
}

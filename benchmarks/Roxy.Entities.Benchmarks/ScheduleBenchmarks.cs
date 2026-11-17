// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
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

    int[] concurrentSizes = quick ? [100_000] : [10_000, 100_000, 1_000_000];
    using var pool = new WorkerPool(Math.Max(1, Environment.ProcessorCount - 1));
    foreach (var size in concurrentSizes) RunConcurrent(size, samples, pool);
  }

  /// <summary>
  ///   Four systems that each write a different component, as one group in sequence and as one concurrent group,
  ///   where they form a single batch. Each World has the pool, so the only difference is the group.
  /// </summary>
  [SuppressMessage("ReSharper", "AccessToDisposedClosure",
    Justification =
      "BenchmarkMeasurement.Run invokes the delegates synchronously and returns before anything is disposed.")]
  private static void RunConcurrent(int size, int samples, WorkerPool pool) {
    const int NUDGES = 4;
    var passes = Math.Clamp(2_000_000 / (size * NUDGES), 2, 200_000);
    (string Name, bool Concurrent)[] variants = [
      ("schedule/4-systems sequential", false),
      (FormattableString.Invariant($"schedule/4-systems concurrent workers={pool.Workers}"), true)
    ];
    foreach (var (name, concurrent) in variants) {
      using var world = BenchmarkComponents.CreateRuntime(pool).CreateWorld();
      for (var index = 0; index < size; index++) {
        var entity = world.Create();
        world.Add(entity, new BenchmarkComponents.Position(Vector3.Zero));
        world.Add(entity, new BenchmarkComponents.Velocity(Vector3.Zero));
        world.Add(entity, new BenchmarkComponents.Drive(Vector3.Zero));
        world.Add(entity, new BenchmarkComponents.Health(0));
      }

      using var schedule = world.Schedule()
        .Group("Nudge", group =>
        {
          if (concurrent) {
            group.RunConcurrently();
          }

          group.Add<NudgePositionSystem>().Add<NudgeVelocitySystem>().Add<NudgeDriveSystem>()
            .Add<NudgeHealthSystem>();
        })
        .Build();
      var update = world.Query().Write<BenchmarkComponents.Position>().Prepare();
      var read = world.Query().Read<BenchmarkComponents.Position>().Prepare();
      BenchmarkMeasurement.Run(FormattableString.Invariant($"{name} n={size} passes={passes}"),
        size * passes * NUDGES, samples, () => QueryBenchmarks.ResetPositions(update),
        () => SchedulePasses(schedule, passes), () => QueryBenchmarks.ChecksumQuery(read), (long)size * passes,
        static () => { });
    }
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

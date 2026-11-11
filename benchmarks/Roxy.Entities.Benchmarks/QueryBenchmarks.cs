// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under zlib license.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using static Roxy.Entities.Benchmarks.BenchmarkComponents;
using static Roxy.Entities.Benchmarks.BenchmarkSystems;

namespace Roxy.Entities.Benchmarks;

/// <summary>
///   Compares ways of doing the same per-row work over the same data: a plain array baseline, a prepared query with
///   typed column access, the same query with column handles, and a generated system runner. Two more runners
///   scale the work by one, taking the scale from a per-run input and from a World resource; they are compared
///   with each other, since both do one more multiplication per row than the rest.
/// </summary>
internal static class QueryBenchmarks {
  private const int LOOKUP_SEED = 1234;

  internal static void Run(bool quick) {
    var capacity = PositionVelocityCapacity;
    int[] sizes = quick ? [1025] : [1, capacity - 1, capacity, capacity + 1, 1025, 1_000_000];
    int[] lookups = quick ? [1025] : [1025, 1_000_000];
    var samples = Program.Samples(quick);
    foreach (var size in sizes) RunSequential(size, samples);
    foreach (var size in lookups) RunRandomLookup(size, samples);
  }

  [SuppressMessage("ReSharper", "AccessToDisposedClosure",
    Justification =
      "BenchmarkMeasurement.Run invokes the delegates synchronously and returns before the World is disposed.")]
  private static void RunSequential(int size, int samples) {
    var passes = Math.Clamp(2_000_000 / size, 4, 200_000);
    using var world = CreateRuntime().CreateWorld();
    var entities = Populate(world, size);
    var expectedChunks = (size + PositionVelocityCapacity - 1) / PositionVelocityCapacity;
    if (world.GetStatistics().ChunkCount != expectedChunks) {
      throw new InvalidOperationException(FormattableString.Invariant(
        $"n={size}: expected {expectedChunks} chunks, found {world.GetStatistics().ChunkCount}."));
    }

    var positions = new Position[size];
    var velocities = new Velocity[size];
    for (var index = 0; index < size; index++) velocities[index] = new Velocity(InitialVelocity(index));
    var update = world.Query().Write<Position>().Read<Velocity>().Prepare();
    var positionColumn = update.Column<Position>();
    var velocityColumn = update.Column<Velocity>();
    var read = world.Query().Read<Position>().Prepare();
    var runner = MoveSystem.Prepare(world);
    world.SetResource(new Scale { Value = 1 });
    var inputRunner = MoveByInputSystem.Prepare(world);
    var resourceRunner = MoveByResourceSystem.Prepare(world);
    var expected = passes * SumVelocityX(size);
    var resetWorld = () => ResetPositions(update);
    var worldChecksum = () => ChecksumQuery(read);
    (string Name, Action Reset, Action Body, Func<long> Checksum)[] variants = [
      ("array", () => Array.Clear(positions), () => ArrayPasses(positions, velocities, passes),
        () => ChecksumArray(positions)),
      ("query", resetWorld, () => QueryPasses(update, passes), worldChecksum),
      ("query-handles", resetWorld, () => HandlePasses(update, positionColumn, velocityColumn, passes),
        worldChecksum),
      ("runner", resetWorld, () => RunnerPasses(runner, passes), worldChecksum),
      ("runner-input", resetWorld, () => InputRunnerPasses(inputRunner, passes), worldChecksum),
      ("runner-resource", resetWorld, () => ResourceRunnerPasses(resourceRunner, passes), worldChecksum)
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
      BenchmarkMeasurement.Run(FormattableString.Invariant($"{variant.Name}/sequential n={size} passes={passes}"),
        size * passes, samples, variant.Reset, variant.Body, variant.Checksum, expected, static () => { });

    var statistics = world.GetStatistics();
    Console.WriteLine(FormattableString.Invariant(
      $"  chunks={statistics.ChunkCount}; active native={statistics.ActivePayloadBytes} B; peak native={statistics.PeakPayloadBytes} B; entities={entities.Length}"));
  }

  [SuppressMessage("ReSharper", "AccessToDisposedClosure",
    Justification =
      "BenchmarkMeasurement.Run invokes the delegates synchronously and returns before the World is disposed.")]
  private static void RunRandomLookup(int size, int samples) {
    var passes = Math.Clamp(200_000 / size, 1, 200_000);
    using var world = CreateRuntime().CreateWorld();
    var entities = Populate(world, size);
    var order = new Entity[size];
    entities.CopyTo(order, 0);
    new Random(LOOKUP_SEED).Shuffle(order);
    var update = world.Query().Write<Position>().Read<Velocity>().Prepare();
    var read = world.Query().Read<Position>().Prepare();
    var expected = passes * SumVelocityX(size);
    BenchmarkMeasurement.Run(FormattableString.Invariant($"write-scope/random-get n={size} passes={passes}"),
      size * passes, samples, () => ResetPositions(update), () => LookupPasses(world, order, passes),
      () => ChecksumQuery(read), expected, static () => { });
  }

  internal static Entity[] Populate(World world, int size) {
    var entities = new Entity[size];
    for (var index = 0; index < size; index++) {
      var entity = world.Create();
      world.Add(entity, new Position(Vector3.Zero));
      world.Add(entity, new Velocity(InitialVelocity(index)));
      entities[index] = entity;
    }

    return entities;
  }

  private static Vector3 InitialVelocity(int index)
    => new(index % 5 + 1, 1, 2);

  internal static long SumVelocityX(int size) {
    long sum = 0;
    for (var index = 0; index < size; index++) sum += index % 5 + 1;
    return sum;
  }

  private static void ArrayPasses(Position[] positions, Velocity[] velocities, int passes) {
    for (var pass = 0; pass < passes; pass++) {
      for (var row = 0; row < positions.Length; row++) positions[row].Value += velocities[row].Value;
    }
  }

  private static void QueryPasses(PreparedQuery query, int passes) {
    for (var pass = 0; pass < passes; pass++) {
      using var scope = query.Write();
      foreach (var chunk in scope) {
        var positions = chunk.Write<Position>();
        var velocities = chunk.Read<Velocity>();
        for (var row = 0; row < positions.Length; row++) positions[row].Value += velocities[row].Value;
      }
    }
  }

  private static void HandlePasses(PreparedQuery query, QueryColumn<Position> positionColumn,
    QueryColumn<Velocity> velocityColumn, int passes) {
    for (var pass = 0; pass < passes; pass++) {
      using var scope = query.Write();
      foreach (var chunk in scope) {
        var positions = chunk.Write(positionColumn);
        var velocities = chunk.Read(velocityColumn);
        for (var row = 0; row < positions.Length; row++) positions[row].Value += velocities[row].Value;
      }
    }
  }

  private static void RunnerPasses(MoveSystem.Runner runner, int passes) {
    for (var pass = 0; pass < passes; pass++) runner.Run(default);
  }

  private static void InputRunnerPasses(MoveByInputSystem.Runner runner, int passes) {
    var scale = new Scale { Value = 1 };
    for (var pass = 0; pass < passes; pass++) runner.Run(default, in scale);
  }

  private static void ResourceRunnerPasses(MoveByResourceSystem.Runner runner, int passes) {
    for (var pass = 0; pass < passes; pass++) runner.Run(default);
  }

  private static void LookupPasses(World world, Entity[] order, int passes) {
    using var scope = world.Write();
    for (var pass = 0; pass < passes; pass++)
      foreach (var entity in order)
        scope.Get<Position>(entity).Value += scope.Get<Velocity>(entity).Value;
  }

  internal static void ResetPositions(PreparedQuery update) {
    using var scope = update.Write();
    foreach (var chunk in scope) chunk.Write<Position>().Clear();
  }

  private static long ChecksumArray(Position[] positions) {
    long sum = 0;
    foreach (var position in positions) sum += (long)position.Value.X;
    return sum;
  }

  internal static long ChecksumQuery(PreparedQuery read) {
    long sum = 0;
    using var scope = read.Read();
    foreach (var chunk in scope) {
      foreach (var position in chunk.Read<Position>()) sum += (long)position.Value.X;
    }

    return sum;
  }
}

// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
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
///   with each other, since both do one more multiplication per row than the rest. Two others are compared with
///   the plain runner: one over a column that can be disabled, and one with a change filter when nothing changed.
/// </summary>
internal static class QueryBenchmarks {
  private const int LOOKUP_SEED = 1234;

  internal static void Run(bool quick) {
    var capacity = PositionVelocityCapacity;
    int[] sizes = quick ? [1025] : [1, capacity - 1, capacity, capacity + 1, 1025, 1_000_000];
    int[] lookups = quick ? [1025] : [1025, 1_000_000];
    var samples = Program.Samples(quick);
    foreach (var size in sizes) {
      RunSequential(size, samples);
      RunEnableable(size, samples);
    }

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

    RunUnchanged(world, update, read, size, passes, samples);
    var statistics = world.GetStatistics();
    Console.WriteLine(FormattableString.Invariant(
      $"  chunks={statistics.ChunkCount}; active native={statistics.ActivePayloadBytes} B; peak native={statistics.PeakPayloadBytes} B; entities={entities.Length}"));
  }

  // A runner with a change filter when nothing changed: it acquires access, walks the chunks and skips every one.
  // The operation count is the one of the other variants, so the line reads as the cost per row not visited.
  private static void RunUnchanged(World world, PreparedQuery update, PreparedQuery read, int size, int passes,
    int samples) {
    var runner = MoveChangedSystem.Prepare(world);
    // Equivalence gate: the first run sees every chunk and does the same work as one pass of the others.
    ResetPositions(update);
    runner.Run(default);
    if (ChecksumQuery(read) != SumVelocityX(size)) {
      throw new InvalidOperationException(FormattableString.Invariant(
        $"n={size}: runner-changed first run checksum {ChecksumQuery(read)} differs from {SumVelocityX(size)}."));
    }

    // From here on only positions are written, so the expected result of any number of runs is no work at all.
    BenchmarkMeasurement.Run(FormattableString.Invariant($"runner-changed/sequential n={size} passes={passes}"),
      size * passes, samples, () => ResetPositions(update), () => UnchangedPasses(runner, passes),
      () => ChecksumQuery(read), 0, static () => { });
  }

  // The same work as runner/sequential over a column that can be disabled, with every row enabled. It has a World
  // of its own because the bit column changes the capacity of the chunks.
  [SuppressMessage("ReSharper", "AccessToDisposedClosure",
    Justification =
      "BenchmarkMeasurement.Run invokes the delegates synchronously and returns before the World is disposed.")]
  private static void RunEnableable(int size, int samples) {
    var passes = Math.Clamp(2_000_000 / size, 4, 200_000);
    using var world = CreateRuntime().CreateWorld();
    for (var index = 0; index < size; index++) {
      var entity = world.Create();
      world.Add(entity, new Position(Vector3.Zero));
      world.Add(entity, new Drive(InitialVelocity(index)));
    }

    var update = world.Query().Write<Position>().Prepare();
    var read = world.Query().Read<Position>().Prepare();
    var runner = MoveEnabledSystem.Prepare(world);
    BenchmarkMeasurement.Run(FormattableString.Invariant($"runner-enableable/sequential n={size} passes={passes}"),
      size * passes, samples, () => ResetPositions(update), () => EnabledPasses(runner, passes),
      () => ChecksumQuery(read), passes * SumVelocityX(size), static () => { });
  }

  private static void UnchangedPasses(MoveChangedSystem.Runner runner, int passes) {
    for (var pass = 0; pass < passes; pass++) runner.Run(default);
  }

  private static void EnabledPasses(MoveEnabledSystem.Runner runner, int passes) {
    for (var pass = 0; pass < passes; pass++) runner.Run(default);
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

    // The same work through lookups. A query hands them out per chunk, so one entity of its own drives the loop.
    world.Add(world.Create(), new Health(0));
    var writing = world.Query().All<Health>().WriteLookup<Position>().ReadLookup<Velocity>().Prepare();
    var positions = writing.Lookup<Position>();
    var velocities = writing.Lookup<Velocity>();
    BenchmarkMeasurement.Run(FormattableString.Invariant($"write-lookup/random-find n={size} passes={passes}"),
      size * passes, samples, () => ResetPositions(update),
      () => WriteLookupPasses(writing, positions, velocities, order, passes), () => ChecksumQuery(read), expected,
      static () => { });

    var reading = world.Query().All<Health>().ReadLookup<Velocity>().Prepare();
    var sources = reading.Lookup<Velocity>();
    var sum = 0d;
    BenchmarkMeasurement.Run(FormattableString.Invariant($"read-scope/random-get n={size} passes={passes}"),
      size * passes, samples, () => sum = 0, () => sum = ReadPasses(world, order, passes), () => (long)sum,
      expected, static () => { });
    BenchmarkMeasurement.Run(FormattableString.Invariant($"read-lookup/random-find n={size} passes={passes}"),
      size * passes, samples, () => sum = 0, () => sum = ReadLookupPasses(reading, sources, order, passes),
      () => (long)sum, expected, static () => { });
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

  private static void WriteLookupPasses(PreparedQuery query, QueryLookup<Position> positions,
    QueryLookup<Velocity> velocities, Entity[] order, int passes) {
    using var scope = query.Write();
    foreach (var chunk in scope) {
      var targets = chunk.WriteLookup(positions);
      var sources = chunk.ReadLookup(velocities);
      for (var pass = 0; pass < passes; pass++)
        foreach (var entity in order)
          targets.Find(entity).Value.Value += sources.Find(entity).Value.Value;
    }
  }

  private static double ReadPasses(World world, Entity[] order, int passes) {
    var sum = 0d;
    using var scope = world.Read();
    for (var pass = 0; pass < passes; pass++)
      foreach (var entity in order)
        sum += scope.Get<Velocity>(entity).Value.X;
    return sum;
  }

  private static double ReadLookupPasses(PreparedQuery query, QueryLookup<Velocity> velocities, Entity[] order,
    int passes) {
    var sum = 0d;
    using var scope = query.Read();
    foreach (var chunk in scope) {
      var sources = chunk.ReadLookup(velocities);
      for (var pass = 0; pass < passes; pass++)
        foreach (var entity in order)
          sum += sources.Find(entity).Value.Value.X;
    }

    return sum;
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

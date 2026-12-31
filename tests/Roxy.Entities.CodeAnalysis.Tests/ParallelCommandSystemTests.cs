// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Roxy.Entities.CodeAnalysis.Tests.Fixtures;
using Roxy.Entities.CodeAnalysis.Tests.Harness;
using static Roxy.Entities.CodeAnalysis.Tests.Fixtures.ParallelSystems;

namespace Roxy.Entities.CodeAnalysis.Tests;

/// <summary>
///   Exercises parallel systems that record commands: their generated runners leave in the buffer, and after
///   playback in the World, what the same kernel leaves when it runs chunk after chunk.
/// </summary>
[SuppressMessage("ReSharper", "AccessToDisposedClosure",
  Justification = "A run only returns after every thread finished, so nothing captured is disposed early.")]
public sealed class ParallelCommandSystemTests {
  private const int WORKERS = 3;
  private const int MANY = 12_000;

  private const string PREAMBLE = """
    using Roxy.Entities;
    [Component] public struct Position : IComponent { public float X; }
    public struct Step { public float Value; }

    """;

  /// <summary>Three workers, a pool without workers, or no pool at all.</summary>
  public static TheoryData<int> Modes => [WORKERS, 0, -1];

  [Theory]
  [MemberData(nameof(Modes))]
  public void Creations_and_what_is_added_to_them_end_as_in_the_sequential_run(int workers) {
    using var pool = CreatePool(workers);
    using var plain = CreateWorld(pool);
    using var parallel = CreateWorld(pool);
    var plainEntities = Populate(plain);
    var parallelEntities = Populate(parallel);
    using var plainCommands = plain.CreateCommandBuffer();
    using var parallelCommands = parallel.CreateCommandBuffer();

    SpawnSystem.Prepare(plain).Run(default, plainCommands);
    SpawnParallelSystem.Prepare(parallel).Run(default, parallelCommands);

    AssertSameRecording(plainCommands, parallelCommands);
    // One creation and two additions for each player, and half of the entities are players.
    Assert.Equal(3 * (MANY / 2), parallelCommands.GetStatistics().Count);
    AssertSamePlayback(plain, plainEntities, plainCommands, parallel, parallelEntities, parallelCommands);
    Assert.Equal((uint)(MANY + MANY / 2), parallel.EntityCount);
  }

  [Theory]
  [MemberData(nameof(Modes))]
  public void References_to_creations_end_as_in_the_sequential_run(int workers) {
    using var pool = CreatePool(workers);
    using var plain = CreateWorld(pool);
    using var parallel = CreateWorld(pool);
    Populate(plain);
    Populate(parallel);
    using var plainCommands = plain.CreateCommandBuffer();
    using var parallelCommands = parallel.CreateCommandBuffer();
    foreach (var buffer in new[] { plainCommands, parallelCommands }) buffer.Create();

    PairSystem.Prepare(plain).Run(default, plainCommands);
    PairParallelSystem.Prepare(parallel).Run(default, parallelCommands);
    Assert.True(plainCommands.Playback().Succeeded);
    Assert.True(parallelCommands.Playback().Succeeded);

    var pairs = ReadPairs(parallel);
    Assert.Equal(MANY / 2, pairs.Count);
    Assert.Equal(ReadPairs(plain), pairs);
  }

  [Theory]
  [MemberData(nameof(Modes))]
  public void Commands_on_existing_entities_end_as_in_the_sequential_run(int workers) {
    using var pool = CreatePool(workers);
    using var plain = CreateWorld(pool);
    using var parallel = CreateWorld(pool);
    var plainEntities = Populate(plain);
    var parallelEntities = Populate(parallel);
    plain.SetResource(new Boost { Value = 7 });
    parallel.SetResource(new Boost { Value = 7 });
    using var plainCommands = plain.CreateCommandBuffer();
    using var parallelCommands = parallel.CreateCommandBuffer();

    CullSystem.Prepare(plain).Run(default, plainCommands, new Step(100));
    CullParallelSystem.Prepare(parallel).Run(default, parallelCommands, new Step(100));

    AssertSameRecording(plainCommands, parallelCommands);
    AssertSamePlayback(plain, plainEntities, plainCommands, parallel, parallelEntities, parallelCommands);
    using var read = parallel.Read();
    // Entity 1 is not frozen and its health leaves a remainder of one: it was set, with the input and the resource.
    Assert.Equal(1 + 100 + 7, read.Get<Health>(parallelEntities[1]).Value);
  }

  [Theory]
  [MemberData(nameof(Modes))]
  public void A_system_that_writes_and_records_ends_as_in_the_sequential_run(int workers) {
    using var pool = CreatePool(workers);
    using var plain = CreateWorld(pool);
    using var parallel = CreateWorld(pool);
    var plainEntities = Populate(plain);
    var parallelEntities = Populate(parallel);
    using var plainCommands = plain.CreateCommandBuffer();
    using var parallelCommands = parallel.CreateCommandBuffer();

    CalmSystem.Prepare(plain).Run(default, plainCommands);
    CalmParallelSystem.Prepare(parallel).Run(default, parallelCommands);

    AssertSameRecording(plainCommands, parallelCommands);
    AssertSamePlayback(plain, plainEntities, plainCommands, parallel, parallelEntities, parallelCommands);
    using var read = parallel.Read();
    // Entity 0 had its stun enabled: the column was written during the run and the stun disabled by playback.
    Assert.Equal(5, read.Get<Health>(parallelEntities[0]).Value);
    Assert.False(read.IsEnabled<Stunned>(parallelEntities[0]));
  }

  [Fact]
  public void A_parallel_system_records_into_the_buffer_of_its_group_and_the_next_group_sees_the_effect() {
    using var pool = new WorkerPool(WORKERS);
    using var world = CreateWorld(pool);
    Populate(world);
    var tally = new Tally();
    using var schedule = world.Schedule()
      .Group("Spawn", static group => group.Add<SpawnParallelSystem>())
      .Group("Count", group => group.Add(new TallyParallelSystem(tally)))
      .Build();

    schedule.Run();

    // The entities spawned in the first group exist when the second one runs.
    Assert.Equal(MANY + MANY / 2, tally.Rows);
    Assert.Equal((uint)(MANY + MANY / 2), world.EntityCount);
  }

  [Theory]
  [MemberData(nameof(Modes))]
  public void An_exception_of_Execute_leaves_the_buffer_as_it_was(int workers) {
    using var pool = CreatePool(workers);
    using var world = CreateWorld(pool);
    var entities = Populate(world);
    using var commands = world.CreateCommandBuffer();
    commands.Destroy(entities[0]);
    var runner = TripRecordingParallelSystem.Prepare(world);

    var thrown = Assert.Throws<InvalidOperationException>(()
      => runner.Run(new TripRecordingParallelSystem(MANY / 2), commands));

    Assert.Equal("Tripped.", thrown.Message);
    Assert.Equal(1, commands.GetStatistics().Count);
    Assert.Equal(CommandBufferState.Recording, commands.State);
    // The runner records normally afterwards.
    runner.Run(new TripRecordingParallelSystem(int.MinValue), commands);
    Assert.Equal(1 + MANY, commands.GetStatistics().Count);
  }

  [Fact]
  public void A_missing_buffer_is_rejected_before_any_access_is_taken() {
    using var world = CreateWorld(null);
    Populate(world);
    var runner = SpawnParallelSystem.Prepare(world);

    Assert.Throws<ArgumentNullException>(() => runner.Run(default, null!));

    // No access was left behind: a structural change works.
    world.Add(world.Create(), new Health(1));
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void A_warmed_up_run_that_records_does_not_allocate_on_the_calling_thread(bool withWorkers) {
    using var pool = new WorkerPool(WORKERS);
    using var world = CreateWorld(withWorkers ? pool : null);
    Populate(world);
    using var commands = world.CreateCommandBuffer();
    var runner = SpawnParallelSystem.Prepare(world);
    for (var round = 0; round < 3; round++) {
      commands.Reset();
      runner.Run(default, commands);
    }

    var before = AllocationMeasurement.Start();
    for (var round = 0; round < 10; round++) {
      commands.Reset();
      runner.Run(default, commands);
    }

    var after = GC.GetAllocatedBytesForCurrentThread();
    Assert.Equal(before, after);
  }

  [Fact]
  public void A_parallel_runner_that_records_hands_the_buffer_to_the_scope_and_reads_the_one_of_each_chunk() {
    var compilation = GeneratorHarness.Compile(PREAMBLE + """
    [System] [Parallel] public readonly partial struct Recording : ISystem {
      public void Execute(Entity entity, in Position position, CommandBuffer buffer, [Input] in Step step) { }
    }
    [System] [Parallel] public readonly partial struct Silent : ISystem {
      public void Execute(ref Position position) { }
    }
    """);
    var (output, result) = GeneratorHarness.RunGenerator(compilation);
    Assert.Empty(GeneratorHarness.Errors(output));
    var texts = result.GeneratedTrees.ToDictionary(static tree => Path.GetFileName(tree.FilePath),
      static tree => tree.ToString(), StringComparer.Ordinal);
    var recording = texts.Single(static pair => pair.Key.StartsWith("Recording.", StringComparison.Ordinal)).Value;
    var silent = texts.Single(static pair => pair.Key.StartsWith("Silent.", StringComparison.Ordinal)).Value;

    // The call a caller already writes for a sequential system: the system, the buffer, then the inputs.
    Assert.Contains(
      "public void Run(in Recording system, global::Roxy.Entities.CommandBuffer @buffer, in global::Step @step)",
      recording, StringComparison.Ordinal);
    Assert.Contains("global::System.ArgumentNullException.ThrowIfNull(@buffer);", recording,
      StringComparison.Ordinal);
    Assert.Contains("__scope.ForEachParallel(__work, @buffer);", recording, StringComparison.Ordinal);
    Assert.Contains("var @buffer = __chunk.Commands;", recording, StringComparison.Ordinal);
    Assert.DoesNotContain("Commands", silent, StringComparison.Ordinal);
    Assert.Contains("__scope.ForEachParallel(__work);", silent, StringComparison.Ordinal);
  }

  private static WorkerPool? CreatePool(int workers)
    => workers < 0 ? null : new WorkerPool(workers);

  // The health of the second entity of each pair, in order, after checking that it refers to the first one.
  private static List<int> ReadPairs(World world) {
    var query = world.Query().Read<Health>().Read<Follower>().Prepare();
    var pairs = new List<int>();
    using var read = world.Read();
    using var scope = query.Read();
    foreach (var chunk in scope)
      for (var row = 0; row < chunk.Count; row++) {
        var health = chunk.Read<Health>()[row].Value;
        var followers = chunk.ReadBuffers<Follower>()[row];
        Assert.Equal(2, followers.Length);
        Assert.Equal(chunk.Entities[row], followers[0].Target);
        Assert.Equal(-health, read.Get<Health>(followers[1].Target).Value);
        pairs.Add(health);
      }

    return pairs;
  }

  private static World CreateWorld(WorkerPool? pool) {
    var builder = new RuntimeBuilder().AddModule<TestModule>();
    return (pool is null ? builder : builder.UseWorkers(pool)).Build().CreateWorld();
  }

  // Every entity has a health equal to its index; the other components follow different periods.
  private static Entity[] Populate(World world) {
    var entities = new Entity[MANY];
    for (var index = 0; index < MANY; index++) {
      var entity = world.Create();
      entities[index] = entity;
      world.Add(entity, new Health(index));
      if (index % 2 == 0) {
        world.Add<Player>(entity);
      }

      if (index % 5 == 0) {
        world.Add(entity, new Position(new Vector3(index, 0, 0)));
      }

      if (index % 7 == 3) {
        world.Add<Frozen>(entity);
      }

      if (index % 4 == 0) {
        world.Add(entity, new Stunned(index % 9));
      }
    }

    using var write = world.Write();
    for (var index = 0; index < MANY; index += 4) write.SetEnabled<Stunned>(entities[index], index % 8 == 0);
    return entities;
  }

  // The two buffers are of different Worlds, so their entities differ; what they recorded has the same shape.
  private static void AssertSameRecording(CommandBuffer plain, CommandBuffer parallel) {
    Assert.True(plain.GetStatistics().Count > 0);
    Assert.Equal(plain.GetStatistics().Count, parallel.GetStatistics().Count);
    Assert.Equal(plain.GetStatistics().PayloadBytes, parallel.GetStatistics().PayloadBytes);
  }

  private static void AssertSamePlayback(World plain, Entity[] plainEntities, CommandBuffer plainCommands,
    World parallel, Entity[] parallelEntities, CommandBuffer parallelCommands) {
    var plainResult = plainCommands.Playback();
    var parallelResult = parallelCommands.Playback();
    Assert.Equal(PlaybackError.None, plainResult.Error);
    Assert.Equal(plainResult, parallelResult);
    Assert.Equal(plain.EntityCount, parallel.EntityCount);
    using (var plainRead = plain.Read())
    using (var parallelRead = parallel.Read()) {
      for (var index = 0; index < plainEntities.Length; index++) {
        var alive = plain.Exists(plainEntities[index]);
        Assert.Equal(alive, parallel.Exists(parallelEntities[index]));
        if (!alive) {
          continue;
        }

        Assert.Equal(plainRead.Get<Health>(plainEntities[index]).Value,
          parallelRead.Get<Health>(parallelEntities[index]).Value);
        Assert.Equal(plainRead.Has<Frozen>(plainEntities[index]), parallelRead.Has<Frozen>(parallelEntities[index]));
      }
    }

    // Entities created by playback have no handle here, so they are compared in the order the Worlds hold them.
    Assert.Equal(Everything(plain), Everything(parallel));
  }

  private static List<(int Health, bool Frozen)> Everything(World world) {
    var values = new List<(int Health, bool Frozen)>();
    var query = world.Query().Read<Health>().Prepare();
    using var scope = query.Read();
    foreach (var chunk in scope) {
      var frozen = chunk.Has<Frozen>();
      foreach (var health in chunk.Read<Health>()) values.Add((health.Value, frozen));
    }

    return values;
  }
}

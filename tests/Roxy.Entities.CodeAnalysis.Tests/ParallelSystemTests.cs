// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Roxy.Entities.CodeAnalysis.Classification;
using Roxy.Entities.CodeAnalysis.Tests.Fixtures;
using Roxy.Entities.CodeAnalysis.Tests.Harness;
using static Roxy.Entities.CodeAnalysis.Tests.Fixtures.ParallelSystems;

namespace Roxy.Entities.CodeAnalysis.Tests;

/// <summary>
///   Exercises systems marked as parallel: their generated runners hand the chunks to the worker pool, and what
///   they leave in a World is what the same kernel leaves when it runs chunk after chunk.
/// </summary>
[SuppressMessage("ReSharper", "AccessToDisposedClosure",
  Justification = "A run only returns after every thread finished, so nothing captured is disposed early.")]
public sealed class ParallelSystemTests {
  private const int WORKERS = 3;
  private const int MANY = 12_000;

  private const string PREAMBLE = """
    using Roxy.Entities;
    [Component] public struct Position : IComponent { public float X; }
    public struct Step { public float Value; }
    public struct Gravity { public float Value; }

    """;

  [Theory]
  [InlineData(WORKERS)]
  [InlineData(0)]
  [InlineData(-1)]
  public void A_written_column_with_entity_input_and_resource_ends_as_in_the_sequential_run(int workers) {
    using var pool = workers < 0 ? null : new WorkerPool(workers);
    using var plain = CreateWorld(pool);
    using var parallel = CreateWorld(pool);
    var plainEntities = Populate(plain);
    var parallelEntities = Populate(parallel);
    plain.SetResource(new Boost { Value = 5 });
    parallel.SetResource(new Boost { Value = 5 });

    GrowSystem.Prepare(plain).Run(new GrowSystem(3), new Step(2));
    GrowParallelSystem.Prepare(parallel).Run(new GrowParallelSystem(3), new Step(2));

    AssertSameHealth(plain, plainEntities, parallel, parallelEntities);
    using var read = parallel.Read();
    // (2 + 5) * 3, plus the generation of a first-generation entity.
    Assert.Equal(7 * 3 + (int)parallelEntities[0].Generation, read.Get<Health>(parallelEntities[0]).Value);
  }

  [Fact]
  public void Filters_and_optional_components_select_and_write_as_in_the_sequential_run() {
    using var pool = new WorkerPool(WORKERS);
    using var plain = CreateWorld(pool);
    using var parallel = CreateWorld(pool);
    var plainEntities = Populate(plain);
    var parallelEntities = Populate(parallel);

    MixSystem.Prepare(plain).Run(default);
    MixParallelSystem.Prepare(parallel).Run(default);

    AssertSameHealth(plain, plainEntities, parallel, parallelEntities);
    using var plainRead = plain.Read();
    using var parallelRead = parallel.Read();
    for (var index = 0; index < MANY; index += 5)
      Assert.Equal(plainRead.Get<Position>(plainEntities[index]).Value,
        parallelRead.Get<Position>(parallelEntities[index]).Value);
  }

  [Fact]
  public void Components_that_can_be_disabled_are_skipped_row_by_row_as_in_the_sequential_run() {
    using var pool = new WorkerPool(WORKERS);
    using var plain = CreateWorld(pool);
    using var parallel = CreateWorld(pool);
    var plainEntities = Populate(plain);
    var parallelEntities = Populate(parallel);

    ShakeSystem.Prepare(plain).Run(default);
    ShakeParallelSystem.Prepare(parallel).Run(default);

    AssertSameHealth(plain, plainEntities, parallel, parallelEntities);
  }

  [Fact]
  public void A_change_filter_remembers_its_previous_run_as_in_the_sequential_run() {
    using var pool = new WorkerPool(WORKERS);
    using var plain = CreateWorld(pool);
    using var parallel = CreateWorld(pool);
    var plainEntities = Populate(plain);
    var parallelEntities = Populate(parallel);
    var plainRunner = FollowSystem.Prepare(plain);
    var parallelRunner = FollowParallelSystem.Prepare(parallel);

    // Everything is new to the first run, nothing to the second, and one chunk to the third.
    for (var round = 0; round < 3; round++) {
      if (round == 2) {
        Push(plain, plainEntities[^1]);
        Push(parallel, parallelEntities[^1]);
      }

      plainRunner.Run(default);
      parallelRunner.Run(default);
      AssertSameHealth(plain, plainEntities, parallel, parallelEntities);
    }

    using var read = parallel.Read();
    // The last entity has a velocity, so it ran in the first round and in the third.
    Assert.Equal(MANY - 1 + 2, read.Get<Health>(parallelEntities[^1]).Value);
  }

  [Fact]
  public void A_system_that_only_reads_sees_every_selected_row_once() {
    using var pool = new WorkerPool(WORKERS);
    using var world = CreateWorld(pool);
    Populate(world);
    var plain = new Tally();
    var parallel = new Tally();

    TallySystem.Prepare(world).Run(new TallySystem(plain));
    TallyParallelSystem.Prepare(world).Run(new TallyParallelSystem(parallel));

    Assert.Equal(MANY, parallel.Rows);
    Assert.Equal(plain.Total, parallel.Total);
  }

  [Fact]
  public void Parallel_systems_are_scheduled_and_ordered_like_any_other() {
    using var pool = new WorkerPool(WORKERS);
    using var world = CreateWorld(pool);
    var entities = Populate(world);
    using var schedule = world.Schedule()
      .Group("Only", static group => group.Add<DoubleParallelSystem>().Add<RaiseParallelSystem>())
      .Build();

    schedule.Run();

    using var read = world.Read();
    // Raised first, then doubled; added the other way round.
    Assert.Equal((10 + 3) * 2, read.Get<Health>(entities[10]).Value);
    Assert.Equal((MANY - 1 + 3) * 2, read.Get<Health>(entities[^1]).Value);
  }

  [Fact]
  public void An_exception_of_Execute_reaches_the_caller_and_the_runner_stays_usable() {
    using var pool = new WorkerPool(WORKERS);
    using var world = CreateWorld(pool);
    var entities = Populate(world);
    var runner = TripParallelSystem.Prepare(world);

    var thrown = Assert.Throws<InvalidOperationException>(() => runner.Run(new TripParallelSystem(MANY / 2)));

    Assert.Equal("Tripped.", thrown.Message);
    // Access was released: a structural change works, and so does another run.
    world.Add(world.Create(), new Health(1));
    runner.Run(new TripParallelSystem(int.MinValue));
    using var read = world.Read();
    Assert.Equal(MANY / 2, Math.Abs(read.Get<Health>(entities[MANY / 2]).Value));
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void A_warmed_up_parallel_run_does_not_allocate_on_the_calling_thread(bool withWorkers) {
    using var pool = new WorkerPool(WORKERS);
    using var world = CreateWorld(withWorkers ? pool : null);
    Populate(world);
    world.SetResource(new Boost { Value = 1 });
    var runner = GrowParallelSystem.Prepare(world);
    var system = new GrowParallelSystem(1);
    var step = new Step(1);
    runner.Run(system, step);
    runner.Run(system, step);

    var before = GC.GetAllocatedBytesForCurrentThread();
    for (var round = 0; round < 10; round++) runner.Run(system, step);
    var after = GC.GetAllocatedBytesForCurrentThread();

    Assert.Equal(before, after);
  }

  [Fact]
  public void A_parallel_runner_hands_its_chunks_to_the_scope_and_a_plain_one_does_not() {
    var compilation = GeneratorHarness.Compile(PREAMBLE + """
    [System] [Parallel] public readonly partial struct Writing : ISystem {
      public void Execute(ref Position position, [Input] in Step step, [Resource] in Gravity gravity) { }
    }
    [System] [Parallel] public readonly partial struct Reading : ISystem {
      public void Execute(in Position position) { }
    }
    [System] public readonly partial struct Plain : ISystem {
      public void Execute(ref Position position) { }
    }
    """);
    var (output, result) = GeneratorHarness.RunGenerator(compilation);
    Assert.Empty(GeneratorHarness.Errors(output));
    var texts = result.GeneratedTrees.ToDictionary(static tree => Path.GetFileName(tree.FilePath),
      static tree => tree.ToString(), StringComparer.Ordinal);
    var writing = texts.Single(static pair => pair.Key.StartsWith("Writing.", StringComparison.Ordinal)).Value;
    var reading = texts.Single(static pair => pair.Key.StartsWith("Reading.", StringComparison.Ordinal)).Value;
    var plain = texts.Single(static pair => pair.Key.StartsWith("Plain.", StringComparison.Ordinal)).Value;

    Assert.Contains("global::Roxy.Entities.IWriteChunkWork", writing, StringComparison.Ordinal);
    Assert.Contains("__scope.ForEachParallel(__work);", writing, StringComparison.Ordinal);
    Assert.Contains("global::Roxy.Entities.IReadChunkWork", reading, StringComparison.Ordinal);
    Assert.Contains("__scope.ForEachParallel(__work);", reading, StringComparison.Ordinal);
    // The same call a caller already writes: the system, then the inputs.
    Assert.Contains("public void Run(in Writing system, in global::Step @step)", writing, StringComparison.Ordinal);
    Assert.DoesNotContain("ForEachParallel", plain, StringComparison.Ordinal);
    Assert.DoesNotContain("ChunkWork", plain, StringComparison.Ordinal);
  }

  [Fact]
  public void Parallel_is_part_of_the_model_of_a_system() {
    var compilation = GeneratorHarness.Compile(PREAMBLE + """
    [System] [Parallel] public readonly partial struct Marked : ISystem {
      public void Execute(ref Position position) { }
    }
    [System] public readonly partial struct Plain : ISystem {
      public void Execute(ref Position position) { }
    }
    """);
    Assert.True(SystemClassifier.Classify(compilation.GetTypeByMetadataName("Marked")!,
      TestContext.Current.CancellationToken).Model!.Parallel);
    Assert.False(SystemClassifier.Classify(compilation.GetTypeByMetadataName("Plain")!,
      TestContext.Current.CancellationToken).Model!.Parallel);
  }

  private static World CreateWorld(WorkerPool? pool) {
    var builder = new RuntimeBuilder().AddModule<TestModule>();
    return (pool is null ? builder : builder.UseWorkers(pool)).Build().CreateWorld();
  }

  // Every entity has a health equal to its index. The other components follow different periods, so the Worlds
  // have many archetypes, and each archetype has several chunks.
  private static Entity[] Populate(World world) {
    var entities = new Entity[MANY];
    for (var index = 0; index < MANY; index++) {
      var entity = world.Create();
      entities[index] = entity;
      world.Add(entity, new Health(index));
      if (index % 2 == 0) {
        world.Add<Player>(entity);
      }

      if (index % 3 == 2) {
        world.Add(entity, new Velocity(Vector3.One));
      }

      if (index % 5 == 0) {
        world.Add(entity, new Position(new Vector3(index, 0, 0)));
      }

      if (index % 7 == 0) {
        world.Add<Frozen>(entity);
      }

      if (index % 4 == 0) {
        world.Add(entity, new Stunned(index % 9));
      }

      if (index % 3 != 0) {
        world.Add<Visible>(entity);
      }
    }

    using var write = world.Write();
    for (var index = 0; index < MANY; index++) {
      if (index % 4 == 0) {
        write.SetEnabled<Stunned>(entities[index], index % 8 == 0);
      }

      if (index % 3 != 0) {
        write.SetEnabled<Visible>(entities[index], index % 2 == 0);
      }
    }

    return entities;
  }

  private static void Push(World world, Entity entity) {
    using var write = world.Write();
    write.Set(entity, new Velocity(Vector3.UnitX));
  }

  private static void AssertSameHealth(World plain, Entity[] plainEntities, World parallel,
    Entity[] parallelEntities) {
    using var plainRead = plain.Read();
    using var parallelRead = parallel.Read();
    var changed = 0;
    for (var index = 0; index < plainEntities.Length; index++) {
      var expected = plainRead.Get<Health>(plainEntities[index]).Value;
      Assert.Equal(expected, parallelRead.Get<Health>(parallelEntities[index]).Value);
      changed += expected == index ? 0 : 1;
    }

    // A comparison of two untouched Worlds would prove nothing.
    Assert.True(changed > 0);
  }
}

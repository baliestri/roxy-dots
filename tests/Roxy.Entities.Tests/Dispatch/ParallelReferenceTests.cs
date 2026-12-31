// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Roxy.Entities.Tests.Fixtures;
using static Roxy.Entities.Tests.Dispatch.DispatchFixtures;
using static Roxy.Entities.Tests.Fixtures.ReferenceComponents;

namespace Roxy.Entities.Tests.Dispatch;

/// <summary>
///   Exercises references recorded by parallel traversals and concurrent groups: they reach the entities they reach
///   when the same work is recorded into one buffer, although their creations are renumbered on the way.
/// </summary>
[SuppressMessage("ReSharper", "AccessToDisposedClosure",
  Justification = "A traversal only returns after every thread finished, so nothing captured is disposed early.")]
public sealed class ParallelReferenceTests {
  /// <summary>Three workers, a pool without workers, or no pool at all.</summary>
  public static TheoryData<int> Modes => [WORKERS, 0, -1];

  [Theory]
  [MemberData(nameof(Modes))]
  public void Families_end_as_in_the_sequential_recording(int workers) {
    using var pool = CreatePool(workers);
    var runtime = CreateRuntime(pool);
    using var sequential = runtime.CreateWorld();
    using var parallel = runtime.CreateWorld();
    foreach (var world in new[] { sequential, parallel }) CreateHealthy(world, MANY);

    using var expected = sequential.CreateCommandBuffer();
    using var actual = parallel.CreateCommandBuffer();
    // Creations of the buffer itself come first, so the ones of the traversal are renumbered after them.
    foreach (var buffer in new[] { expected, actual }) RecordFamily(buffer, -5);

    using (var scope = sequential.Query().Read<Health>().Prepare().Read()) {
      foreach (var chunk in scope) RecordFamilies(chunk.Read<Health>(), expected);
    }

    using (var scope = parallel.Query().Read<Health>().Prepare().Read()) {
      scope.ForEachParallel(new Families(), actual);
    }

    foreach (var buffer in new[] { expected, actual }) RecordFamily(buffer, -9);
    Assert.Equal(PlaybackError.None, expected.Playback().Error);
    Assert.Equal(PlaybackError.None, actual.Playback().Error);

    var families = ReadFamilies(parallel);
    Assert.Equal(MANY + 2, families.Count);
    Assert.Equal(ReadFamilies(sequential), families);
    parallel.ValidateInvariants();
  }

  [Theory]
  [InlineData(WORKERS, true)]
  [InlineData(WORKERS, false)]
  [InlineData(0, true)]
  [InlineData(-1, true)]
  public void References_pass_through_a_concurrent_group(int workers, bool concurrent) {
    using var pool = CreatePool(workers);
    using var world = CreateRuntime(pool).CreateWorld();
    foreach (var entity in CreateHealthy(world, MANY)) world.Add(entity, new Position(Vector3.One));

    using var schedule = world.Schedule().Group("Spawn", group =>
    {
      if (concurrent) {
        group.RunConcurrently();
      }

      // Both only read, so they share a batch. The second hands its commands over twice when the group is concurrent.
      group.Add(new Spawner(false)).Add(new Spawner(true));
    }).Build();
    schedule.Run();

    var families = ReadFamilies(world);
    Assert.Equal(2 * MANY, families.Count);
    Assert.Equal(families[..MANY], families[MANY..]);
    world.ValidateInvariants();
  }

  [Theory]
  [MemberData(nameof(Modes))]
  public void A_reference_is_refused_in_another_chunk(int workers) {
    using var pool = CreatePool(workers);
    using var world = CreateRuntime(pool).CreateWorld();
    CreateHealthy(world, MANY);
    using var commands = world.CreateCommandBuffer();
    var work = new Leak();

    Assert.Throws<InvalidOperationException>(() =>
    {
      using var read = world.Query().Read<Health>().Prepare().Read();
      read.ForEachParallel(work, commands);
    });
    Assert.Equal(0, commands.GetStatistics().Count);

    // Nor after the traversal, in the buffer that received its commands.
    var holder = commands.Create();
    Assert.Throws<InvalidOperationException>(() => commands.Add(holder, new Pair(work.Kept, 0, default)));
  }

  [Fact]
  public void A_warm_traversal_that_records_references_allocates_nothing_on_the_calling_thread() {
    using var pool = new WorkerPool(WORKERS);
    using var world = CreateRuntime(pool).CreateWorld();
    CreateHealthy(world, MANY);
    using var commands = world.CreateCommandBuffer();
    var query = world.Query().Read<Health>().Prepare();
    var work = new Families();
    for (var warmup = 0; warmup < 5; warmup++) Run();

    var before = AllocationMeasurement.Start();
    for (var iteration = 0; iteration < 8; iteration++) Run();
    Assert.Equal(0L, GC.GetAllocatedBytesForCurrentThread() - before);
    return;

    void Run() {
      commands.Reset();
      using var scope = query.Read();
      scope.ForEachParallel(work, commands);
    }
  }

  private static Runtime CreateRuntime(WorkerPool? pool) {
    var builder = CreateReferenceBuilder();
    return pool is null ? builder.Build() : builder.UseWorkers(pool).Build();
  }

  private static WorkerPool? CreatePool(int workers)
    => workers < 0 ? null : new WorkerPool(workers);

  private static void RecordFamilies(ReadOnlySpan<Health> healths, CommandBuffer commands) {
    foreach (var health in healths) RecordFamily(commands, health.Value);
  }

  // A parent, and a child that refers to it and to itself, and sits it outside the chunk.
  private static void RecordFamily(CommandBuffer commands, int number) {
    var parent = commands.Create();
    commands.Add(parent, new Position(new Vector3(number)));
    var child = commands.Create();
    var reference = commands.Reference(parent);
    commands.Add(child, new Pair(reference, number, commands.Reference(child)));
    commands.AddBuffer(child, [new Seat(0, default), new Seat(1, reference), new Seat(number, reference)]);
  }

  /// <summary>The numbers of the children, in order, after checking what each one refers to.</summary>
  private static List<int> ReadFamilies(World world) {
    var numbers = new List<int>();
    var query = world.Query().Read<Pair>().Read<Seat>().Prepare();
    using var read = world.Read();
    using var scope = query.Read();
    foreach (var chunk in scope) {
      var pairs = chunk.Read<Pair>();
      for (var row = 0; row < pairs.Length; row++) {
        var pair = pairs[row];
        Assert.Equal(chunk.Entities[row], pair.Second);
        Assert.Equal(pair.Number, read.Get<Position>(pair.First).Value.X);
        Assert.Equal([new Seat(0, default), new Seat(1, pair.First), new Seat(pair.Number, pair.First)],
          chunk.ReadBuffers<Seat>()[row].AsReadOnlySpan().ToArray());
        numbers.Add(pair.Number);
      }
    }

    return numbers;
  }

  private sealed class Families : IReadChunkWork {
    public void Execute(QueryReadChunk chunk)
      => RecordFamilies(chunk.Read<Health>(), chunk.Commands);
  }

  /// <summary>Uses in each chunk the reference that the first one created.</summary>
  private sealed class Leak : IReadChunkWork {
    private object? _kept;

    internal Entity Kept => (Entity)_kept!;

    public void Execute(QueryReadChunk chunk) {
      var holder = chunk.Commands.Create();
      Interlocked.CompareExchange(ref _kept, chunk.Commands.Reference(holder), null);
      chunk.Commands.Add(holder, new Pair(Kept, 0, default));
    }
  }

  /// <summary>Records a family for each health, chunk after chunk or through a parallel traversal.</summary>
  private readonly struct Spawner(bool parallel) : ISchedulable<Spawner> {
    private readonly bool _parallel = parallel;

    public static IScheduledSystem Schedule(World world, in Spawner system)
      => new Running(world.Query().Read<Health>().Prepare(), system._parallel);

    public static void DeclareAccess(ScheduleAccess access)
      => access.Read<Health>();
  }

  private sealed class Running(PreparedQuery query, bool parallel) : IScheduledSystem {
    private readonly Families _work = new();

    public void Run(CommandBuffer commands) {
      using var scope = query.Read();
      if (parallel) {
        scope.ForEachParallel(_work, commands);
        return;
      }

      foreach (var chunk in scope) RecordFamilies(chunk.Read<Health>(), commands);
    }
  }
}

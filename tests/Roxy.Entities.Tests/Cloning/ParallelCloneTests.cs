// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using static Roxy.Entities.Tests.Dispatch.DispatchFixtures;
using static Roxy.Entities.Tests.Fixtures.CloneComponents;
using static Roxy.Entities.Tests.Fixtures.ReferenceComponents;

namespace Roxy.Entities.Tests.Cloning;

/// <summary>Clones recorded by parallel traversals and concurrent groups give what a sequential recording gives.</summary>
[SuppressMessage("ReSharper", "AccessToDisposedClosure",
  Justification = "A traversal only returns after every thread finished, so nothing captured is disposed early.")]
public sealed class ParallelCloneTests {
  private const int SPAWNERS = 5000;

  /// <summary>Three workers, a pool without workers, or no pool at all.</summary>
  public static TheoryData<int> Modes => [WORKERS, 0, -1];

  [Theory]
  [MemberData(nameof(Modes))]
  public void A_parallel_traversal_clones_like_a_sequential_one(int workers) {
    using var pool = CreatePool(workers);
    var runtime = CreateRuntime(pool);
    using var sequential = runtime.CreateWorld();
    using var parallel = runtime.CreateWorld();
    var expected = Spawn(sequential, static (query, prototype, commands) =>
    {
      using var scope = query.Read();
      foreach (var chunk in scope) RecordClones(chunk.Read<Health>(), prototype, commands);
    });
    var actual = Spawn(parallel, static (query, prototype, commands) =>
    {
      using var scope = query.Read();
      scope.ForEachParallel(new Cloning(prototype), commands);
    });
    Assert.Equal(expected, actual);
    parallel.ValidateInvariants();
  }

  [Theory]
  [InlineData(WORKERS, true)]
  [InlineData(WORKERS, false)]
  [InlineData(0, true)]
  [InlineData(-1, true)]
  public void Clones_pass_through_a_concurrent_group(int workers, bool concurrent) {
    using var pool = CreatePool(workers);
    using var world = CreateRuntime(pool).CreateWorld();
    CreateHealthy(world, SPAWNERS);
    var prototype = CreatePrototype(world);
    using var schedule = world.Schedule().Group("Spawn", group =>
    {
      if (concurrent) {
        group.RunConcurrently();
      }

      // Both only read, so they share a batch. The second hands its commands over twice when the group is concurrent.
      group.Add(new Spawner(prototype, false)).Add(new Spawner(prototype, true));
    }).Build();
    schedule.Run();
    var numbers = ReadCopies(world, prototype);
    Assert.Equal(4 * SPAWNERS, numbers.Count);
    Assert.Equal(numbers[..(2 * SPAWNERS)], numbers[(2 * SPAWNERS)..]);
    world.ValidateInvariants();
  }

  [Theory]
  [MemberData(nameof(Modes))]
  public void Only_the_call_that_recorded_a_clone_can_use_it(int workers) {
    using var pool = CreatePool(workers);
    using var world = CreateRuntime(pool).CreateWorld();
    CreateHealthy(world, SPAWNERS);
    var prototype = CreatePrototype(world);
    using var commands = world.CreateCommandBuffer();
    var work = new Leak(prototype);
    Assert.Throws<InvalidOperationException>(() =>
    {
      using var read = world.Query().Read<Health>().Prepare().Read();
      read.ForEachParallel(work, commands);
    });
    Assert.Equal(0, commands.GetStatistics().Count);
    Assert.Throws<InvalidOperationException>(() => commands.Clone(work.Kept));
    Assert.Throws<InvalidOperationException>(() => commands.Resolve(work.Kept));
  }

  private static List<int> Spawn(World world, Action<PreparedQuery, Entity, CommandBuffer> record) {
    CreateHealthy(world, SPAWNERS);
    var prototype = CreatePrototype(world);
    using var commands = world.CreateCommandBuffer();
    // Creations of the buffer itself come first, so the ones of the traversal are renumbered after them.
    RecordClone(commands, prototype, -5);
    record(world.Query().Read<Health>().Prepare(), prototype, commands);
    RecordClone(commands, prototype, -9);
    Assert.Equal(PlaybackError.None, commands.Playback().Error);
    var numbers = ReadCopies(world, prototype);
    Assert.Equal(2 * (SPAWNERS + 2), numbers.Count);
    return numbers;
  }

  private static Runtime CreateRuntime(WorkerPool? pool) {
    var builder = CreateCloneBuilder();
    return pool is null ? builder.Build() : builder.UseWorkers(pool).Build();
  }

  private static WorkerPool? CreatePool(int workers)
    => workers < 0 ? null : new WorkerPool(workers);

  private static Entity CreatePrototype(World world) {
    var turret = world.Create();
    var tank = world.Create();
    world.Add(turret, new Pair(tank, 0, turret));
    world.Add(tank, new Tank(turret, 0));
    return tank;
  }

  private static void RecordClones(ReadOnlySpan<Health> healths, Entity prototype, CommandBuffer commands) {
    foreach (var health in healths) RecordClone(commands, prototype, health.Value);
  }

  // A copy of the prototype, and a copy of that copy, which refers to the first.
  private static void RecordClone(CommandBuffer commands, Entity prototype, int number) {
    var copy = commands.Clone(prototype);
    commands.Add(copy, new Unmapped(number, prototype));
    var second = commands.Clone(copy);
    commands.AddBuffer(second, [new Seat(number, commands.Reference(copy))]);
  }

  /// <summary>The numbers of the copies in the order of their entities, after checking what each one refers to.</summary>
  private static List<int> ReadCopies(World world, Entity prototype) {
    var copies = new SortedDictionary<uint, int>();
    var query = world.Query().Read<Tank>().Read<Unmapped>().Prepare();
    using var read = world.Read();
    using var scope = query.Read();
    foreach (var chunk in scope)
      for (var row = 0; row < chunk.Count; row++) {
        var entity = chunk.Entities[row];
        var turret = chunk.Read<Tank>()[row].Turret;
        var number = chunk.Read<Unmapped>()[row].Number;
        Assert.NotEqual(prototype, entity);
        Assert.Equal(new Pair(entity, 0, turret), read.Get<Pair>(turret));
        if (read.Has<Seat>(entity)) {
          var seat = read.GetBuffer<Seat>(entity)[0];
          Assert.Equal(number, seat.Number);
          Assert.Equal(number, read.Get<Unmapped>(seat.Occupant).Number);
          Assert.NotEqual(turret, read.Get<Tank>(seat.Occupant).Turret);
        }

        copies.Add(entity.Index, number);
      }

    return [.. copies.Values];
  }

  private sealed class Cloning(Entity prototype) : IReadChunkWork {
    public void Execute(QueryReadChunk chunk)
      => RecordClones(chunk.Read<Health>(), prototype, chunk.Commands);
  }

  /// <summary>Uses in each chunk the clone that the first one recorded.</summary>
  private sealed class Leak(Entity prototype) : IReadChunkWork {
    private object? _kept;

    internal DeferredEntity Kept => (DeferredEntity)_kept!;

    public void Execute(QueryReadChunk chunk) {
      Interlocked.CompareExchange(ref _kept, chunk.Commands.Clone(prototype), null);
      chunk.Commands.Clone(Kept);
    }
  }

  private readonly struct Spawner(Entity prototype, bool parallel) : ISchedulable<Spawner> {
    private readonly Entity _prototype = prototype;
    private readonly bool _parallel = parallel;

    public static IScheduledSystem Schedule(World world, in Spawner system)
      => new Running(world.Query().Read<Health>().Prepare(), system._prototype, system._parallel);

    public static void DeclareAccess(ScheduleAccess access)
      => access.Read<Health>();
  }

  private sealed class Running(PreparedQuery query, Entity prototype, bool parallel) : IScheduledSystem {
    private readonly Cloning _work = new(prototype);

    public void Run(CommandBuffer commands) {
      using var scope = query.Read();
      if (parallel) {
        scope.ForEachParallel(_work, commands);
        return;
      }

      foreach (var chunk in scope) RecordClones(chunk.Read<Health>(), prototype, commands);
    }
  }
}

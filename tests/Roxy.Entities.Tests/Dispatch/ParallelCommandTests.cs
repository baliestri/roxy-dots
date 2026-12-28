// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Roxy.Entities.Dispatch;
using Roxy.Entities.Tests.Fixtures;
using static Roxy.Entities.Tests.Dispatch.DispatchFixtures;

namespace Roxy.Entities.Tests.Dispatch;

/// <summary>
///   Exercises a parallel traversal that records commands: what reaches the buffer it was given is exactly what
///   the same work records chunk after chunk on one thread, however many threads took part.
/// </summary>
[SuppressMessage("ReSharper", "AccessToDisposedClosure",
  Justification = "A traversal only returns after every thread finished, so nothing captured is disposed early.")]
public sealed class ParallelCommandTests {
  /// <summary>How a World is given threads: three workers, a pool without workers, or no pool at all.</summary>
  public static TheoryData<int> Modes => [WORKERS, 0, -1];

  [Theory]
  [MemberData(nameof(Modes))]
  public void The_buffer_ends_as_if_the_chunks_had_been_recorded_one_after_another(int workers) {
    using var pool = CreatePool(workers);
    using var world = CreateDispatchRuntime(pool).CreateWorld();
    CreateHealthy(world, MANY);
    using var expected = world.CreateCommandBuffer();
    using var actual = world.CreateCommandBuffer();
    RecordSequentially(world, expected);
    var query = world.Query().Read<Health>().Prepare();

    // Whatever the threads do from one run to the next, the recording is the same.
    for (var round = 0; round < 10; round++) {
      actual.Reset();
      Record(query, new Recording(), actual);
      AssertSameRecording(expected, actual);
    }
  }

  [Fact]
  public void More_than_one_thread_records_and_the_order_is_still_the_order_of_the_chunks() {
    using var pool = new WorkerPool(WORKERS);
    using var world = CreateDispatchRuntime(pool).CreateWorld();
    CreateHealthy(world, MANY);
    using var expected = world.CreateCommandBuffer();
    using var actual = world.CreateCommandBuffer();
    RecordSequentially(world, expected);
    using var rendezvous = new Rendezvous();
    var work = new Recording(rendezvous);

    Record(world.Query().Read<Health>().Prepare(), work, actual);

    Assert.Equal(0, work.MissedRendezvous);
    Assert.True(rendezvous.Threads >= 2);
    Assert.Equal(ChunksOf(world), work.Chunks);
    AssertSameRecording(expected, actual);
  }

  [Theory]
  [MemberData(nameof(Modes))]
  public void What_was_recorded_before_and_after_the_traversal_keeps_its_place(int workers) {
    using var pool = CreatePool(workers);
    using var world = CreateDispatchRuntime(pool).CreateWorld();
    var entities = CreateHealthy(world, MANY);
    using var expected = world.CreateCommandBuffer();
    using var actual = world.CreateCommandBuffer();
    // A creation of the buffer itself comes first, so the creations of the traversal are renumbered after it.
    foreach (var buffer in new[] { expected, actual }) buffer.Add(buffer.Create(), new Health(-7));

    RecordSequentially(world, expected);
    Record(world.Query().Read<Health>().Prepare(), new Recording(), actual);
    foreach (var buffer in new[] { expected, actual }) buffer.Destroy(entities[1]);

    AssertSameRecording(expected, actual);
  }

  [Theory]
  [MemberData(nameof(Modes))]
  public void Playing_the_buffer_back_leaves_the_World_the_sequential_recording_leaves(int workers) {
    using var pool = CreatePool(workers);
    var runtime = CreateDispatchRuntime(pool);
    using var sequential = runtime.CreateWorld();
    using var parallel = runtime.CreateWorld();
    CreateHealthy(sequential, MANY);
    CreateHealthy(parallel, MANY);
    using var expected = sequential.CreateCommandBuffer();
    using var actual = parallel.CreateCommandBuffer();
    RecordSequentially(sequential, expected);
    Record(parallel.Query().Read<Health>().Prepare(), new Recording(), actual);

    Assert.Equal(PlaybackError.None, expected.Playback().Error);
    Assert.Equal(PlaybackError.None, actual.Playback().Error);

    // Every row spawned one entity and every third row was destroyed.
    Assert.Equal((uint)(2 * MANY - (MANY + 2) / 3), parallel.EntityCount);
    Assert.Equal(sequential.EntityCount, parallel.EntityCount);
    Assert.Equal(SumOf(sequential), SumOf(parallel));
    Assert.Equal(HealthInOrder(sequential), HealthInOrder(parallel));
  }

  [Theory]
  [MemberData(nameof(Modes))]
  public void Entities_created_with_several_components_go_straight_to_their_archetype(int workers) {
    using var pool = CreatePool(workers);
    using var world = CreateDispatchRuntime(pool).CreateWorld();
    CreateHealthy(world, MANY);
    using var commands = world.CreateCommandBuffer();
    var before = world.GetStatistics().ArchetypeCount;

    Record(world.Query().Read<Health>().Prepare(), new Spawner(), commands);
    Assert.Equal(new PlaybackResult(3 * MANY, -1, PlaybackError.None), commands.Playback());

    // The archetype with only the position, which each entity would pass through, is never created.
    Assert.Equal(before + 1, world.GetStatistics().ArchetypeCount);
    Assert.Equal(2u * MANY, world.EntityCount);
    var spawned = 0;
    using var scope = world.Query().Read<Health>().Read<Position>().Prepare().Read();
    foreach (var chunk in scope) {
      var health = chunk.Read<Health>();
      var positions = chunk.Read<Position>();
      spawned += chunk.Count;
      for (var row = 0; row < chunk.Count; row++) Assert.Equal(health[row].Value, positions[row].Value.X);
    }

    Assert.Equal(MANY, spawned);
  }

  [Theory]
  [MemberData(nameof(Modes))]
  public void Commands_are_counted_once_and_a_second_traversal_reuses_what_the_first_left(int workers) {
    using var pool = CreatePool(workers);
    using var world = CreateDispatchRuntime(pool).CreateWorld();
    CreateHealthy(world, MANY);
    using var commands = world.CreateCommandBuffer();
    var query = world.Query().Read<Health>().Prepare();
    var before = world.GetStatistics().CommandsRecorded;

    Record(query, new Recording(), commands);
    Record(query, new Recording(), commands);

    // Three commands per row, twice.
    Assert.Equal(6 * MANY, commands.GetStatistics().Count);
    Assert.Equal(6 * MANY, commands.GetStatistics().TotalRecorded);
    Assert.Equal(before + 6 * MANY, world.GetStatistics().CommandsRecorded);
  }

  [Fact]
  public void Commands_can_be_recorded_for_another_World_than_the_one_traversed() {
    using var pool = new WorkerPool(WORKERS);
    var runtime = CreateDispatchRuntime(pool);
    using var traversed = runtime.CreateWorld();
    using var other = runtime.CreateWorld();
    CreateHealthy(traversed, MANY);
    using var commands = other.CreateCommandBuffer();

    using (var scope = traversed.Query().Read<Health>().Prepare().Read()) {
      scope.ForEachParallel(new Mirror(), commands);
    }

    Assert.Equal(PlaybackError.None, commands.Playback().Error);
    Assert.Equal((uint)MANY, other.EntityCount);
    Assert.Equal(SumOf(traversed), SumOf(other));
  }

  [Fact]
  public void A_write_traversal_records_commands_too() {
    using var pool = new WorkerPool(WORKERS);
    using var world = CreateDispatchRuntime(pool).CreateWorld();
    CreateHealthy(world, MANY);
    using var commands = world.CreateCommandBuffer();

    using (var scope = world.Query().Write<Health>().Prepare().Write()) {
      scope.ForEachParallel(new Reaper(), commands);
    }

    Assert.Equal(PlaybackError.None, commands.Playback().Error);
    // The work wrote the column and recorded the destruction of the entities it had zeroed.
    Assert.Equal((uint)(MANY / 2), world.EntityCount);
  }

  [Fact]
  public void A_query_that_selects_nothing_leaves_the_buffer_alone() {
    using var world = CreateDispatchRuntime(null).CreateWorld();
    using var commands = world.CreateCommandBuffer();
    commands.Destroy(world.Create());
    var before = commands.GetStatistics();

    Record(world.Query().Read<Health>().Prepare(), new Recording(), commands);

    Assert.Equal(before, commands.GetStatistics());
  }

  [Fact]
  public void A_chunk_has_no_buffer_unless_the_traversal_was_given_one() {
    using var world = CreateDispatchRuntime(null).CreateWorld();
    CreateHealthy(world, 10);
    var query = world.Query().Read<Health>().Prepare();

    Assert.Throws<InvalidOperationException>(() =>
    {
      using var scope = query.Read();
      foreach (var chunk in scope) _ = chunk.Commands;
    });
    // The work asks for the buffer of its chunk, and this traversal has none.
    Assert.Throws<InvalidOperationException>(() =>
    {
      using var scope = query.Read();
      scope.ForEachParallel(new Recording());
    });
  }

  [Fact]
  public void A_missing_buffer_or_one_that_is_not_recording_is_rejected_before_any_chunk_runs() {
    using var world = CreateDispatchRuntime(null).CreateWorld();
    CreateHealthy(world, 10);
    var reading = world.Query().Read<Health>().Prepare();
    var writing = world.Query().Write<Health>().Prepare();
    using var played = world.CreateCommandBuffer();
    played.Playback();
    var work = new Recording();

    Assert.Throws<ArgumentNullException>(() =>
    {
      using var scope = reading.Read();
      scope.ForEachParallel(work, null!);
    });
    Assert.Throws<ArgumentNullException>(() =>
    {
      using var scope = writing.Write();
      scope.ForEachParallel(new Reaper(), null!);
    });
    Assert.Throws<ArgumentNullException>(() =>
    {
      using var scope = reading.Read();
      scope.ForEachParallel(null!, played);
    });
    Assert.Throws<InvalidOperationException>(() =>
    {
      using var scope = reading.Read();
      scope.ForEachParallel(work, played);
    });
    Assert.Equal(0, work.Chunks);
  }

  [Theory]
  [MemberData(nameof(Modes))]
  public void A_creation_is_no_target_for_another_chunk_and_cannot_be_resolved_afterwards(int workers) {
    using var pool = CreatePool(workers);
    using var world = CreateDispatchRuntime(pool).CreateWorld();
    CreateHealthy(world, MANY);
    using var commands = world.CreateCommandBuffer();
    var query = world.Query().Read<Health>().Prepare();
    var keeper = new Keeper();

    Record(query, keeper, commands);
    Assert.Equal(PlaybackError.None, commands.Playback().Error);

    // After playback the entity exists, but not under the name a parallel run gave it.
    Assert.False(commands.TryResolve(keeper.Kept, out var _));
    var unresolved = Assert.Throws<InvalidOperationException>(() => commands.Resolve(keeper.Kept));
    Assert.Contains("parallel run", unresolved.Message, StringComparison.Ordinal);

    // Used as a target by a later run, it is refused where it is used, and that run records nothing.
    commands.Reset();
    var reuse = Assert.Throws<InvalidOperationException>(() => Record(query, new Reuser(keeper.Kept), commands));
    Assert.Contains("parallel run", reuse.Message, StringComparison.Ordinal);
    Assert.Equal(0, commands.GetStatistics().Count);
  }

  [Fact]
  public void The_work_cannot_start_another_traversal_that_records_for_the_same_World() {
    using var world = CreateDispatchRuntime(null).CreateWorld();
    CreateHealthy(world, MANY);
    using var commands = world.CreateCommandBuffer();
    using var inner = world.CreateCommandBuffer();
    var query = world.Query().Read<Health>().Prepare();
    var other = world.Query().Read<Health>().Prepare();

    Assert.Throws<InvalidOperationException>(() => Record(query, new Nested(other, inner), commands));

    Assert.Equal(0, commands.GetStatistics().Count);
    // Both stay usable.
    Record(query, new Recording(), commands);
    Assert.Equal(3 * MANY, commands.GetStatistics().Count);
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void A_warmed_up_traversal_that_records_does_not_allocate_on_the_calling_thread(bool withWorkers) {
    using var pool = new WorkerPool(WORKERS);
    using var world = CreateDispatchRuntime(withWorkers ? pool : null).CreateWorld();
    CreateHealthy(world, MANY);
    using var commands = world.CreateCommandBuffer();
    var query = world.Query().Read<Health>().Prepare();
    var work = new Recording();
    for (var round = 0; round < 3; round++) {
      commands.Reset();
      Record(query, work, commands);
    }

    var before = AllocationMeasurement.Start();
    for (var round = 0; round < 10; round++) {
      commands.Reset();
      Record(query, work, commands);
    }

    var after = GC.GetAllocatedBytesForCurrentThread();
    Assert.Equal(before, after);
    Assert.Equal(3 * MANY, commands.GetStatistics().Count);
  }

  [Fact]
  public void The_calling_thread_does_not_allocate_when_it_records_more_chunks_than_while_warming_up() {
    using var pool = new WorkerPool(WORKERS);
    using var world = CreateDispatchRuntime(pool).CreateWorld();
    CreateHealthy(world, MANY);
    var chunks = ChunksOf(world);
    Assert.True(chunks >= 16, "The traversal must have enough chunks to wake the workers.");
    using var commands = world.CreateCommandBuffer();
    var query = world.Query().Read<Health>().Prepare();
    // While warming up, the calling thread records at most one chunk: it holds the first one it takes until the
    // workers have recorded every other one.
    for (var round = 0; round < 3; round++) {
      commands.Reset();
      using var warming = new CallerLast(Environment.CurrentManagedThreadId, chunks);
      Record(query, warming, commands);
      Assert.False(warming.TimedOut);
      Assert.True(warming.CallerChunks <= 1);
      Assert.Equal(3 * MANY, commands.GetStatistics().Count);
    }

    // With the pool busy, the calling thread records every chunk itself, more than it ever did before.
    using var entered = new ManualResetEventSlim();
    using var release = new ManualResetEventSlim();
    var holder = new Thread(() => pool.TryRun(new Hold(entered, release)));
    holder.Start();
    try {
      Assert.True(entered.Wait(Limit, TestContext.Current.CancellationToken));
      var work = new Recording();
      commands.Reset();

      var before = AllocationMeasurement.Start();
      Record(query, work, commands);
      var after = GC.GetAllocatedBytesForCurrentThread();

      Assert.Equal(before, after);
      Assert.Equal(chunks, work.Chunks);
      Assert.Equal(3 * MANY, commands.GetStatistics().Count);
    }
    finally {
      release.Set();
      Assert.True(holder.Join(Limit));
    }
  }

  private static WorkerPool? CreatePool(int workers)
    => workers < 0 ? null : new WorkerPool(workers);

  private static void Record(PreparedQuery query, IReadChunkWork work, CommandBuffer commands) {
    using var scope = query.Read();
    scope.ForEachParallel(work, commands);
  }

  private static List<int> HealthInOrder(World world) {
    var values = new List<int>();
    var query = world.Query().Read<Health>().Prepare();
    using var scope = query.Read();
    foreach (var chunk in scope) {
      foreach (var health in chunk.Read<Health>()) values.Add(health.Value);
    }

    return values;
  }

  /// <summary>Creates, in the World of the buffer, one entity for every row it reads in another World.</summary>
  private sealed class Mirror : IReadChunkWork {
    public void Execute(QueryReadChunk chunk) {
      var commands = chunk.Commands;
      foreach (var health in chunk.Read<Health>()) commands.Add(commands.Create(), health);
    }
  }

  /// <summary>Records one entity with two components for every row.</summary>
  private sealed class Spawner : IReadChunkWork {
    public void Execute(QueryReadChunk chunk) {
      var commands = chunk.Commands;
      foreach (var health in chunk.Read<Health>()) {
        var spawned = commands.Create();
        commands.Add(spawned, new Position(new Vector3(health.Value, 0, 0)));
        commands.Add(spawned, health);
      }
    }
  }

  /// <summary>Zeroes every odd health and records the destruction of the entities it zeroed.</summary>
  private sealed class Reaper : IWriteChunkWork {
    public void Execute(QueryWriteChunk chunk) {
      var commands = chunk.Commands;
      var entities = chunk.Entities;
      var health = chunk.Write<Health>();
      for (var row = 0; row < health.Length; row++) {
        if (health[row].Value % 2 == 0) {
          continue;
        }

        health[row].Value = 0;
        commands.Destroy(entities[row]);
      }
    }
  }

  /// <summary>Keeps the creation of the first row of the first chunk it sees, which is a misuse it is here to show.</summary>
  private sealed class Keeper : IReadChunkWork {
    [SuppressMessage("Performance", "MA0158:Use System.Threading.Lock",
      Justification = "Lock does not exist on net8.0, which these tests also target.")]
    [SuppressMessage("ReSharper", "ChangeFieldTypeToSystemThreadingLock",
      Justification = "Lock does not exist on net8.0, which these tests also target.")]
    private readonly object _gate = new();

    private bool _kept;

    internal DeferredEntity Kept { get; private set; }

    public void Execute(QueryReadChunk chunk) {
      var created = chunk.Commands.Create();
      chunk.Commands.Add(created, new Health(1));
      lock (_gate) {
        if (_kept) {
          return;
        }

        _kept = true;
        Kept = created;
      }
    }
  }

  /// <summary>Uses a creation of an earlier run as a target.</summary>
  private sealed class Reuser(DeferredEntity stale) : IReadChunkWork {
    public void Execute(QueryReadChunk chunk)
      => chunk.Commands.Add(stale, new Position(default));
  }

  /// <summary>
  ///   Records like <see cref="Recording" />, but the calling thread holds the first chunk it takes until the other
  ///   threads recorded all the others, so it records at most one chunk of the run.
  /// </summary>
  private sealed class CallerLast(int caller, int chunks) : IReadChunkWork, IDisposable {
    private readonly ManualResetEventSlim _othersDone = new();
    private readonly Recording _recording = new();
    private int _others;

    internal int CallerChunks { get; private set; }

    internal bool TimedOut { get; private set; }

    public void Dispose()
      => _othersDone.Dispose();

    public void Execute(QueryReadChunk chunk) {
      if (Environment.CurrentManagedThreadId == caller) {
        CallerChunks++;
        TimedOut |= !_othersDone.Wait(Limit);
        _recording.Execute(chunk);
        return;
      }

      _recording.Execute(chunk);
      if (Interlocked.Increment(ref _others) == chunks - 1) {
        _othersDone.Set();
      }
    }
  }

  /// <summary>Keeps a pool busy: the thread that runs it waits until it is released.</summary>
  private sealed class Hold(ManualResetEventSlim entered, ManualResetEventSlim release) : IPoolWork {
    public void Run(int slot) {
      if (slot != 0) {
        return;
      }

      entered.Set();
      release.Wait(Limit);
    }
  }

  private sealed class Nested(PreparedQuery other, CommandBuffer inner) : IReadChunkWork {
    public void Execute(QueryReadChunk chunk) {
      using var scope = other.Read();
      scope.ForEachParallel(new Recording(), inner);
    }
  }
}

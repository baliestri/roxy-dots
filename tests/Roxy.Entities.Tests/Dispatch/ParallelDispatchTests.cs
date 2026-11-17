// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using Roxy.Entities.Dispatch;
using Roxy.Entities.Tests.Fixtures;
using static Roxy.Entities.Tests.Dispatch.DispatchFixtures;

namespace Roxy.Entities.Tests.Dispatch;

/// <summary>
///   Exercises the traversal of a query that hands its chunks to several threads: every selected chunk is run
///   exactly once, with the same selection as the sequential traversal, wherever the threads come from.
/// </summary>
[SuppressMessage("ReSharper", "AccessToDisposedClosure",
  Justification = "A traversal only returns after every thread finished, so nothing captured is disposed early.")]
public sealed class ParallelDispatchTests {
  [Fact]
  public void A_write_traversal_runs_every_chunk_exactly_once_on_more_than_one_thread() {
    using var pool = new WorkerPool(WORKERS);
    using var world = CreateDispatchRuntime(pool).CreateWorld();
    CreateHealthy(world, MANY);
    var query = world.Query().Write<Health>().Prepare();
    var chunks = ChunksOf(world);
    Assert.True(chunks > WORKERS + 1);
    var before = SumOf(world);
    using var rendezvous = new Rendezvous();
    var work = new Increment(rendezvous);

    using (var scope = query.Write()) {
      scope.ForEachParallel(work);
    }

    Assert.Equal(0, work.MissedRendezvous);
    Assert.True(rendezvous.Threads >= 2);
    Assert.Equal(chunks, work.Chunks);
    Assert.Equal(MANY, work.Rows);
    // Every row was incremented once: a chunk run twice or skipped would change the sum.
    Assert.Equal(before + MANY, SumOf(world));
  }

  [Fact]
  public void A_read_traversal_runs_every_chunk_exactly_once_on_more_than_one_thread() {
    using var pool = new WorkerPool(WORKERS);
    using var world = CreateDispatchRuntime(pool).CreateWorld();
    CreateHealthy(world, MANY);
    var query = world.Query().Read<Health>().Prepare();
    using var rendezvous = new Rendezvous();
    var work = new Sum(rendezvous);

    using (var scope = query.Read()) {
      scope.ForEachParallel(work);
    }

    Assert.Equal(0, work.MissedRendezvous);
    Assert.True(rendezvous.Threads >= 2);
    Assert.Equal(ChunksOf(world), work.Chunks);
    Assert.Equal(SumOf(world), work.Total);
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void Without_workers_everything_runs_on_the_calling_thread(bool emptyPool) {
    using var pool = new WorkerPool(0);
    using var world = CreateDispatchRuntime(emptyPool ? pool : null).CreateWorld();
    CreateHealthy(world, MANY);
    var query = world.Query().Write<Health>().Prepare();
    var threads = new ThreadRecorder();

    using (var scope = query.Write()) {
      scope.ForEachParallel(threads);
    }

    Assert.Equal(ChunksOf(world), threads.Chunks);
    Assert.Equal([Environment.CurrentManagedThreadId], threads.Threads);
  }

  [Fact]
  public void A_disposed_pool_leaves_everything_on_the_calling_thread() {
    var pool = new WorkerPool(WORKERS);
    using var world = CreateDispatchRuntime(pool).CreateWorld();
    CreateHealthy(world, MANY);
    pool.Dispose();
    var query = world.Query().Write<Health>().Prepare();
    var threads = new ThreadRecorder();

    using (var scope = query.Write()) {
      scope.ForEachParallel(threads);
    }

    Assert.Equal(ChunksOf(world), threads.Chunks);
    Assert.Equal([Environment.CurrentManagedThreadId], threads.Threads);
  }

  [Fact]
  public void A_single_chunk_runs_on_the_calling_thread_even_with_workers() {
    using var pool = new WorkerPool(WORKERS);
    using var world = CreateDispatchRuntime(pool).CreateWorld();
    CreateHealthy(world, 10);
    var query = world.Query().Write<Health>().Prepare();
    var threads = new ThreadRecorder();

    using (var scope = query.Write()) {
      scope.ForEachParallel(threads);
    }

    Assert.Equal(1, threads.Chunks);
    Assert.Equal([Environment.CurrentManagedThreadId], threads.Threads);
  }

  [Fact]
  public void Too_few_chunks_for_a_second_thread_run_on_the_calling_thread() {
    using var pool = new WorkerPool(WORKERS);
    using var world = CreateDispatchRuntime(pool).CreateWorld();
    // Grow the World until it has one chunk less than two threads are worth waking for.
    var wanted = 2 * ChunkDispatch.CHUNKS_PER_THREAD - 1;
    while (ChunksOf(world) < wanted) CreateHealthy(world, 50);
    Assert.Equal(wanted, ChunksOf(world));
    var query = world.Query().Write<Health>().Prepare();
    var threads = new ThreadRecorder();

    using (var scope = query.Write()) {
      scope.ForEachParallel(threads);
    }

    Assert.Equal(wanted, threads.Chunks);
    Assert.Equal([Environment.CurrentManagedThreadId], threads.Threads);
  }

  [Fact]
  public void No_more_threads_take_part_than_the_chunks_are_worth() {
    using var pool = new WorkerPool(32);
    using var world = CreateDispatchRuntime(pool).CreateWorld();
    CreateHealthy(world, MANY);
    var chunks = ChunksOf(world);
    var worth = chunks / ChunkDispatch.CHUNKS_PER_THREAD;
    // Far more workers than this many chunks can keep busy.
    Assert.InRange(worth, 2, 16);
    var query = world.Query().Write<Health>().Prepare();
    var threads = new ThreadRecorder();

    for (var round = 0; round < 20; round++) {
      using var scope = query.Write();
      scope.ForEachParallel(threads);
    }

    Assert.Equal(20 * chunks, threads.Chunks);
    Assert.InRange(threads.Threads.Length, 1, worth);
  }

  [Fact]
  public void A_query_that_selects_nothing_never_calls_the_work() {
    using var pool = new WorkerPool(WORKERS);
    using var world = CreateDispatchRuntime(pool).CreateWorld();
    var query = world.Query().Write<Health>().Prepare();
    var work = new Increment();

    using (var scope = query.Write()) {
      scope.ForEachParallel(work);
    }

    Assert.Equal(0, work.Chunks);
  }

  [Fact]
  public void Missing_work_is_rejected() {
    using var world = CreateDispatchRuntime(null).CreateWorld();
    CreateHealthy(world, 10);
    var writing = world.Query().Write<Health>().Prepare();
    var reading = world.Query().Read<Health>().Prepare();
    Assert.Throws<ArgumentNullException>(() =>
    {
      using var scope = writing.Write();
      scope.ForEachParallel(null!);
    });
    Assert.Throws<ArgumentNullException>(() =>
    {
      using var scope = reading.Read();
      scope.ForEachParallel(null!);
    });
  }

  [Fact]
  public void A_scope_that_ended_cannot_start_a_traversal() {
    using var world = CreateDispatchRuntime(null).CreateWorld();
    CreateHealthy(world, 10);
    var query = world.Query().Write<Health>().Prepare();
    var work = new Increment();
    Assert.Throws<InvalidOperationException>(() =>
    {
      var scope = query.Write();
      scope.Dispose();
      scope.ForEachParallel(work);
    });
    Assert.Equal(0, work.Chunks);
  }

  [Fact]
  public void The_work_cannot_start_another_traversal_of_the_same_prepared_query() {
    using var world = CreateDispatchRuntime(null).CreateWorld();
    CreateHealthy(world, MANY);
    var query = world.Query().Read<Health>().Prepare();
    var nested = new Nested(query);

    Assert.Throws<InvalidOperationException>(() =>
    {
      using var scope = query.Read();
      scope.ForEachParallel(nested);
    });
    // The failed traversal left the query usable.
    var work = new Sum();
    using (var scope = query.Read()) {
      scope.ForEachParallel(work);
    }

    Assert.Equal(SumOf(world), work.Total);
  }

  [Fact]
  public void A_change_filter_delivers_only_what_was_written_since_the_previous_traversal() {
    using var pool = new WorkerPool(WORKERS);
    using var world = CreateDispatchRuntime(pool).CreateWorld();
    var entities = CreateHealthy(world, MANY);
    var query = world.Query().Read<Health>().Changed<Health>().Prepare();
    var chunks = world.GetStatistics().ChunkCount;

    Assert.Equal(chunks, Traverse(query).Chunks);
    Assert.Equal(0, Traverse(query).Chunks);
    using (var write = world.Write()) {
      write.Set(entities[^1], new Health(-1));
    }

    Assert.Equal(1, Traverse(query).Chunks);
    Assert.Equal(0, Traverse(query).Chunks);
  }

  [Fact]
  public void A_parallel_write_counts_as_a_change_of_every_chunk_it_borrowed() {
    using var pool = new WorkerPool(WORKERS);
    using var world = CreateDispatchRuntime(pool).CreateWorld();
    CreateHealthy(world, MANY);
    var watcher = world.Query().Read<Health>().Changed<Health>().Prepare();
    var writer = world.Query().Write<Health>().Prepare();
    var chunks = world.GetStatistics().ChunkCount;
    Assert.Equal(chunks, Traverse(watcher).Chunks);

    using (var scope = writer.Write()) {
      scope.ForEachParallel(new Increment());
    }

    Assert.Equal(chunks, Traverse(watcher).Chunks);
    Assert.Equal(0, Traverse(watcher).Chunks);
  }

  [Fact]
  public void Disabled_rows_are_left_out_exactly_as_in_the_sequential_traversal() {
    using var pool = new WorkerPool(WORKERS);
    using var world = CreateDispatchRuntime(pool).CreateWorld();
    var entities = CreateHealthy(world, MANY);
    long expected = 0;
    foreach (var entity in entities) world.Add(entity, new EnableableComponents.Stunned(0));

    using (var write = world.Write()) {
      for (var index = 0; index < entities.Length; index++) {
        var enabled = index % 3 != 0;
        write.SetEnabled<EnableableComponents.Stunned>(entities[index], enabled);
        expected += enabled ? index : 0;
      }
    }

    var query = world.Query().Read<Health>().All<EnableableComponents.Stunned>().Prepare();
    var work = new Sum();
    using (var scope = query.Read()) {
      scope.ForEachParallel(work);
    }

    Assert.Equal(expected, work.Total);
  }

  [Fact]
  public void Chunks_created_between_traversals_are_picked_up() {
    using var pool = new WorkerPool(WORKERS);
    using var world = CreateDispatchRuntime(pool).CreateWorld();
    CreateHealthy(world, 10);
    var query = world.Query().Read<Health>().Prepare();
    Assert.Equal(1, Traverse(query).Chunks);

    // Far more chunks than the list held the first time.
    CreateHealthy(world, MANY * 4);
    var work = Traverse(query);
    Assert.Equal(world.GetStatistics().ChunkCount, work.Chunks);
    Assert.Equal(SumOf(world), work.Total);
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void A_warmed_up_traversal_does_not_allocate_on_the_calling_thread(bool withWorkers) {
    using var pool = new WorkerPool(WORKERS);
    using var world = CreateDispatchRuntime(withWorkers ? pool : null).CreateWorld();
    CreateHealthy(world, MANY);
    var query = world.Query().Write<Health>().Prepare();
    var work = new Increment();
    Run(query, work);
    Run(query, work);

    var before = GC.GetAllocatedBytesForCurrentThread();
    for (var round = 0; round < 10; round++) Run(query, work);
    var after = GC.GetAllocatedBytesForCurrentThread();

    Assert.Equal(before, after);
  }

  private static void Run(PreparedQuery query, IWriteChunkWork work) {
    using var scope = query.Write();
    scope.ForEachParallel(work);
  }

  private static Sum Traverse(PreparedQuery query) {
    var work = new Sum();
    using var scope = query.Read();
    scope.ForEachParallel(work);
    return work;
  }

  private sealed class ThreadRecorder : IWriteChunkWork {
    private readonly HashSet<int> _threads = [];
    private int _chunks;

    internal int Chunks => _chunks;

    internal int[] Threads {
      get
      {
        lock (_threads) {
          return [.. _threads];
        }
      }
    }

    public void Execute(QueryWriteChunk chunk) {
      Interlocked.Increment(ref _chunks);
      lock (_threads) {
        _threads.Add(Environment.CurrentManagedThreadId);
      }
    }
  }

  private sealed class Nested(PreparedQuery query) : IReadChunkWork {
    public void Execute(QueryReadChunk chunk) {
      using var scope = query.Read();
      scope.ForEachParallel(new Sum());
    }
  }
}

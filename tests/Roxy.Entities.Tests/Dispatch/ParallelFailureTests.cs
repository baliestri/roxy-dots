// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using static Roxy.Entities.Tests.Dispatch.DispatchFixtures;

namespace Roxy.Entities.Tests.Dispatch;

/// <summary>
///   Exercises a parallel traversal whose work throws: the exception reaches the caller, the other threads stop
///   taking chunks, and the World, the query and the pool stay usable.
/// </summary>
[SuppressMessage("ReSharper", "AccessToDisposedClosure",
  Justification = "A traversal only returns after every thread finished, so nothing captured is disposed early.")]
public sealed class ParallelFailureTests {
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void An_exception_of_the_work_reaches_the_caller_as_it_was_thrown(bool withWorkers) {
    using var pool = new WorkerPool(WORKERS);
    using var world = CreateDispatchRuntime(withWorkers ? pool : null).CreateWorld();
    CreateHealthy(world, MANY);
    var query = world.Query().Write<Health>().Prepare();
    var work = new Failing();

    var thrown = Assert.Throws<ChunkFailure>(() =>
    {
      using var scope = query.Write();
      scope.ForEachParallel(work);
    });

    Assert.Contains(thrown, work.Thrown);
    Assert.Contains(nameof(Failing), thrown.StackTrace, StringComparison.Ordinal);
  }

  [Fact]
  public void Alone_the_caller_stops_at_the_first_chunk_that_fails() {
    using var world = CreateDispatchRuntime(null).CreateWorld();
    CreateHealthy(world, MANY);
    var query = world.Query().Write<Health>().Prepare();
    var work = new Failing();

    var thrown = Assert.Throws<ChunkFailure>(() =>
    {
      using var scope = query.Write();
      scope.ForEachParallel(work);
    });

    Assert.Equal(1, work.Started);
    Assert.Equal(0, thrown.First);
  }

  [Fact]
  public void When_several_threads_fail_the_failure_of_the_earliest_chunk_is_the_one_thrown() {
    using var pool = new WorkerPool(WORKERS);
    using var world = CreateDispatchRuntime(pool).CreateWorld();
    CreateHealthy(world, MANY);
    var query = world.Query().Write<Health>().Prepare();
    var chunks = ChunksOf(world);
    using var rendezvous = new Rendezvous();
    // Nobody fails before a second thread is inside the work, so at least two chunks fail.
    var work = new Failing(rendezvous);

    var thrown = Assert.Throws<ChunkFailure>(() =>
    {
      using var scope = query.Write();
      scope.ForEachParallel(work);
    });

    Assert.True(work.Thrown.Count >= 2);
    // Chunks hold ascending ranges of health, so the lowest first value is the earliest chunk.
    Assert.Equal(work.Thrown.Min(static failure => failure.First), thrown.First);
    // Each thread stopped at its own failure; nobody started another chunk afterwards.
    Assert.True(chunks > WORKERS + 1);
    Assert.InRange(work.Started, 2, WORKERS + 1);
    Assert.Equal(work.Started, work.Thrown.Count);
  }

  [Fact]
  public void A_failure_releases_access_and_leaves_the_query_and_the_pool_usable() {
    using var pool = new WorkerPool(WORKERS);
    using var world = CreateDispatchRuntime(pool).CreateWorld();
    CreateHealthy(world, MANY);
    var query = world.Query().Write<Health>().Prepare();
    Assert.Throws<ChunkFailure>(() =>
    {
      using var scope = query.Write();
      scope.ForEachParallel(new Failing());
    });

    // A structural change needs every access released.
    world.Add(world.Create(), new Health(0));
    using var rendezvous = new Rendezvous();
    var work = new Increment(rendezvous);
    using (var scope = query.Write()) {
      scope.ForEachParallel(work);
    }

    Assert.Equal(0, work.MissedRendezvous);
    Assert.Equal(MANY + 1, work.Rows);
  }

  [Fact]
  public void What_was_written_before_a_failure_stays_written() {
    using var world = CreateDispatchRuntime(null).CreateWorld();
    CreateHealthy(world, MANY);
    var query = world.Query().Write<Health>().Prepare();
    var before = SumOf(world);
    Assert.Throws<ChunkFailure>(() =>
    {
      using var scope = query.Write();
      scope.ForEachParallel(new Failing());
    });

    // The failing work replaced the first health of its chunk, which was zero, by minus one.
    Assert.Equal(before - 1, SumOf(world));
  }
}

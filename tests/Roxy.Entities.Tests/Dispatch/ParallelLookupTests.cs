// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Numerics;
using Roxy.Entities.Tests.Fixtures;
using static Roxy.Entities.Tests.Dispatch.DispatchFixtures;

namespace Roxy.Entities.Tests.Dispatch;

/// <summary>Exercises lookups while several threads or several systems use one World.</summary>
public sealed class ParallelLookupTests {
  private const int NODES = 7;
  private const int SLOTS = 4;

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void A_parallel_traversal_reads_through_a_lookup_what_a_sequential_one_reads(bool withWorkers) {
    using var pool = new WorkerPool(WORKERS);
    using var world = CreateDispatchRuntime(withWorkers ? pool : null).CreateWorld();
    var entities = CreateHealthy(world, MANY);
    var query = world.Query().Read<Health>().ReadLookup<Health>().Prepare();
    var work = new Follow(entities, query.Lookup<Health>());
    long expected = 0;
    for (var index = 0; index < MANY; index++) expected += (long)index * (MANY - 1 - index);
    for (var round = 0; round < 2; round++) Run(query, work);
    Assert.Equal(2 * expected, work.Total);

    var before = AllocationMeasurement.Start();
    for (var round = 0; round < 10; round++) Run(query, work);
    var after = GC.GetAllocatedBytesForCurrentThread();
    Assert.Equal(before, after);
    Assert.Equal(12 * expected, work.Total);
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void A_parallel_traversal_writes_its_rows_from_what_a_lookup_reads(bool withWorkers) {
    using var pool = new WorkerPool(WORKERS);
    using var world = CreateDispatchRuntime(withWorkers ? pool : null).CreateWorld();
    var entities = CreateHealthy(world, MANY);
    var nodes = new Entity[NODES];
    for (var index = 0; index < NODES; index++) {
      nodes[index] = world.Create();
      world.Add(nodes[index], new Position(new Vector3(index, 0, 0)));
    }

    var query = world.Query().Write<Health>().ReadLookup<Position>().Prepare();
    using (var scope = query.Write()) {
      scope.ForEachParallel(new Copy(nodes, query.Lookup<Position>()));
    }

    using var read = world.Read();
    for (var index = 0; index < MANY; index++) Assert.Equal(index % NODES, read.Get<Health>(entities[index]).Value);
  }

  [Fact]
  public void A_query_that_writes_through_a_lookup_cannot_run_in_parallel() {
    using var world = CreateDispatchRuntime(null).CreateWorld();
    CreateHealthy(world, 1);
    var query = world.Query().Read<Health>().WriteLookup<Position>().Prepare();
    using var commands = world.CreateCommandBuffer();
    var work = new Untouched();
    Assert.Throws<InvalidOperationException>(() =>
    {
      using var scope = query.Write();
      scope.ForEachParallel(work);
    });
    Assert.Throws<InvalidOperationException>(() =>
    {
      using var scope = query.Write();
      scope.ForEachParallel(work, commands);
    });
    Assert.Equal(0, work.Chunks);
  }

  [Fact]
  public void Lookups_held_together_conflict_when_one_of_them_writes() {
    using var world = CreateDispatchRuntime(null).CreateWorld();
    var readsHealth = world.Query().Read<Position>().ReadLookup<Health>().Prepare();
    var alsoReadsHealth = world.Query().ReadLookup<Health>().Prepare();
    var writesHealth = world.Query().Read<Position>().WriteLookup<Health>().Prepare();
    var writesColumn = world.Query().Write<Health>().Prepare();
    var readsColumn = world.Query().Read<Health>().Prepare();
    var readsOptional = world.Query().OptionalRead<Health>().Prepare();
    var watchesHealth = world.Query().Changed<Health>().Prepare();
    using (world.OpenBatch(SLOTS)) {
      using (readsHealth.Read()) {
        using (alsoReadsHealth.Read()) { }

        AssertConflict(writesHealth);
        AssertConflict(writesColumn);
      }

      using (writesHealth.Write()) {
        AssertConflict(writesColumn);
        AssertConflict(writesHealth);
        Assert.Throws<InvalidOperationException>(() => readsHealth.Read().Dispose());
        Assert.Throws<InvalidOperationException>(() => watchesHealth.Read().Dispose());
        Assert.Throws<InvalidOperationException>(() => readsColumn.Read().Dispose());
        Assert.Throws<InvalidOperationException>(() => readsOptional.Read().Dispose());
      }

      using (writesColumn.Write()) {
        AssertConflict(writesHealth);
        Assert.Throws<InvalidOperationException>(() => readsHealth.Read().Dispose());
      }

      using (watchesHealth.Read()) {
        AssertConflict(writesHealth);
      }

      using (readsColumn.Read()) {
        AssertConflict(writesHealth);
      }

      using (readsOptional.Read()) {
        AssertConflict(writesHealth);
      }
    }
  }

  private static void AssertConflict(PreparedQuery query) {
    var thrown = Assert.Throws<InvalidOperationException>(() => query.Write().Dispose());
    Assert.Contains("'Health'", thrown.Message, StringComparison.Ordinal);
  }

  private static void Run(PreparedQuery query, IReadChunkWork work) {
    using var scope = query.Read();
    scope.ForEachParallel(work);
  }

  /// <summary>
  ///   Adds up the health of each row times the health of the entity opposite to it, which is in another chunk for
  ///   most of them. The product depends on which entity the lookup found; a plain sum would not.
  /// </summary>
  private sealed class Follow(Entity[] entities, QueryLookup<Health> lookup) : IReadChunkWork {
    private long _total;

    internal long Total => Interlocked.Read(ref _total);

    public void Execute(QueryReadChunk chunk) {
      var targets = chunk.ReadLookup(lookup);
      long sum = 0;
      foreach (var health in chunk.Read<Health>())
        sum += (long)health.Value * targets.Find(entities[^(health.Value + 1)]).Value.Value;
      Interlocked.Add(ref _total, sum);
    }
  }

  /// <summary>Replaces the health of each row with the position of the node it belongs to.</summary>
  private sealed class Copy(Entity[] nodes, QueryLookup<Position> lookup) : IWriteChunkWork {
    public void Execute(QueryWriteChunk chunk) {
      var positions = chunk.ReadLookup(lookup);
      foreach (ref var health in chunk.Write<Health>())
        health.Value = (int)positions.Find(nodes[health.Value % NODES]).Value.Value.X;
    }
  }

  private sealed class Untouched : IWriteChunkWork {
    internal int Chunks { get; private set; }

    public void Execute(QueryWriteChunk chunk)
      => Chunks++;
  }
}

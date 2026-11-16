// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under zlib license.
// See the LICENSE file in the repository root for full license text.

using System.Collections.Concurrent;
using Roxy.Entities.Tests.Fixtures;

namespace Roxy.Entities.Tests.Dispatch;

/// <summary>Worlds with many chunks and the pieces of work the parallel traversal tests hand to a query.</summary>
internal static class DispatchFixtures {
  internal const int WORKERS = 3;
  internal const int MANY = 20_000;
  internal readonly static TimeSpan Limit = TimeSpan.FromSeconds(30);

  internal static Runtime CreateDispatchRuntime(WorkerPool? pool) {
    var builder = new RuntimeBuilder()
      .RegisterComponent<Health>(nameof(Health))
      .RegisterComponent<Position>(nameof(Position))
      .RegisterComponent<EnableableComponents.Stunned>(nameof(EnableableComponents.Stunned));
    return pool is null ? builder.Build() : builder.UseWorkers(pool).Build();
  }

  /// <summary>Creates entities whose health is their creation index, so chunks hold ascending ranges.</summary>
  internal static Entity[] CreateHealthy(World world, int count) {
    var entities = new Entity[count];
    for (var index = 0; index < count; index++) {
      entities[index] = world.Create();
      world.Add(entities[index], new Health(index));
    }

    return entities;
  }

  /// <summary>The number of chunks a sequential traversal of every health delivers.</summary>
  internal static int ChunksOf(World world) {
    var chunks = 0;
    var query = world.Query().Read<Health>().Prepare();
    using var scope = query.Read();
    foreach (var _ in scope) chunks++;
    return chunks;
  }

  internal static long SumOf(World world) {
    long sum = 0;
    var query = world.Query().Read<Health>().Prepare();
    using var scope = query.Read();
    foreach (var chunk in scope) {
      foreach (var health in chunk.Read<Health>()) sum += health.Value;
    }

    return sum;
  }

  /// <summary>
  ///   Holds the first thread that arrives until a second one does, so a test that passes proves two threads were
  ///   inside the work at the same time. Later arrivals pass straight through.
  /// </summary>
  internal sealed class Rendezvous : IDisposable {
    private readonly ManualResetEventSlim _met = new();
    private readonly ConcurrentDictionary<int, bool> _threads = new();

    internal int Threads => _threads.Count;

    public void Dispose()
      => _met.Dispose();

    /// <summary>Returns false when nobody else arrived within the limit.</summary>
    internal bool Arrive() {
      _threads[Environment.CurrentManagedThreadId] = true;
      if (_threads.Count >= 2) {
        _met.Set();
      }

      return _met.Wait(Limit);
    }
  }

  /// <summary>Adds one to the health of every selected row, and counts the chunks and rows it was given.</summary>
  internal sealed class Increment(Rendezvous? rendezvous = null) : IWriteChunkWork {
    private int _chunks;
    private int _missed;
    private int _rows;

    internal int Chunks => _chunks;
    internal int Rows => _rows;
    internal int MissedRendezvous => _missed;

    public void Execute(QueryWriteChunk chunk) {
      if (rendezvous is not null &&
          !rendezvous.Arrive()) {
        Interlocked.Increment(ref _missed);
      }

      var rows = chunk.SelectedRows();
      var health = chunk.Write<Health>();
      var selected = 0;
      for (var row = 0; row < health.Length; row++) {
        if (!rows.Contains(row)) {
          continue;
        }

        health[row].Value++;
        selected++;
      }

      Interlocked.Increment(ref _chunks);
      Interlocked.Add(ref _rows, selected);
    }
  }

  /// <summary>Adds up the health of every selected row.</summary>
  internal sealed class Sum(Rendezvous? rendezvous = null) : IReadChunkWork {
    private int _chunks;
    private int _missed;
    private long _total;

    internal int Chunks => _chunks;
    internal long Total => _total;
    internal int MissedRendezvous => _missed;

    public void Execute(QueryReadChunk chunk) {
      if (rendezvous is not null &&
          !rendezvous.Arrive()) {
        Interlocked.Increment(ref _missed);
      }

      var rows = chunk.SelectedRows();
      var health = chunk.Read<Health>();
      long total = 0;
      for (var row = 0; row < health.Length; row++)
        if (rows.Contains(row)) {
          total += health[row].Value;
        }

      Interlocked.Increment(ref _chunks);
      Interlocked.Add(ref _total, total);
    }
  }

  /// <summary>Carries the first health of the chunk that failed, which tells the chunks apart and orders them.</summary>
  internal sealed class ChunkFailure(int first) : Exception($"Chunk starting at {first} failed.") {
    internal int First { get; } = first;
  }

  /// <summary>Fails in every chunk it is given, after writing to it.</summary>
  internal sealed class Failing(Rendezvous? rendezvous = null) : IWriteChunkWork {
    private int _started;

    internal ConcurrentBag<ChunkFailure> Thrown { get; } = [];
    internal int Started => _started;

    public void Execute(QueryWriteChunk chunk) {
      Interlocked.Increment(ref _started);
      rendezvous?.Arrive();
      var health = chunk.Write<Health>();
      var failure = new ChunkFailure(health[0].Value);
      health[0].Value = -1;
      Thrown.Add(failure);
      throw failure;
    }
  }
}

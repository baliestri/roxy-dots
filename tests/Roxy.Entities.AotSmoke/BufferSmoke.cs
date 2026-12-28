// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using static Roxy.Entities.AotSmoke.SmokeComponents;

namespace Roxy.Entities.AotSmoke;

/// <summary>
///   Exercises buffers as a consumer: elements in the chunk and outside it, through scopes, chunks, lookups, and
///   parallel traversals, and the memory they leave behind.
/// </summary>
internal static class BufferSmoke {
  // Enough chunks for a parallel traversal to wake a worker.
  private const int ENTITIES = 8000;
  private const int WORKERS = 2;

  internal static void Run() {
    using var pool = new WorkerPool(WORKERS);
    using var world = new RuntimeBuilder().AddModule<SmokeModule>().UseWorkers(pool).Build().CreateWorld();
    var entities = new Entity[ENTITIES];
    for (var index = 0; index < ENTITIES; index++) {
      entities[index] = world.Create();
      world.AddBuffer(entities[index], [new Stop(index)]);
    }

    Check(world.GetStatistics().BufferBlockCount == 0, "One stop fits in the chunk.");
    VerifyScopes(world, entities[0]);
    VerifyTraversal(world, entities);
    VerifyLookup(world, entities);
    VerifyRelease(world, entities);
  }

  private static void VerifyScopes(World world, Entity entity) {
    using (var write = world.Write()) {
      var stops = write.GetBuffer<Stop>(entity);
      stops.AddRange([new Stop(1), new Stop(2), new Stop(3)]);
      stops.RemoveAt(0);
      stops.RemoveAtSwapBack(0);
      stops[0] = new Stop(7);
      Check(stops.Length == 2 && stops.Capacity >= 4, "A buffer did not grow.");
      stops.TrimExcess();
      Check(stops.Capacity == 2, "A buffer did not go back to the chunk.");
      stops.Resize(1);
      stops[0] = new Stop(0);
    }

    Check(world.GetStatistics().BufferBlockCount == 0, "A buffer kept memory it does not use.");
  }

  private static void VerifyTraversal(World world, Entity[] entities) {
    var query = world.Query().Write<Stop>().Prepare();
    using (var scope = query.Write()) {
      scope.ForEachParallel(new Extend(query.Buffers<Stop>()));
    }

    Check(world.GetStatistics().BufferBlockCount == ENTITIES, "Every buffer must have grown.");
    using var read = world.Read();
    for (var index = 0; index < ENTITIES; index++) {
      var stops = read.GetBuffer<Stop>(entities[index]);
      Check(stops.Length == 5, "A buffer has the wrong length.");
      for (var stop = 0; stop < stops.Length; stop++)
        Check(stops[stop].Value == index + stop, "A buffer has the wrong elements.");
    }
  }

  private static void VerifyLookup(World world, Entity[] entities) {
    var walker = world.Create();
    world.Add(walker, new Link(entities[3]));
    var found = 0;
    using (var scope = world.Query().Read<Link>().ReadLookup<Stop>().Prepare().Read()) {
      foreach (var chunk in scope) {
        var links = chunk.Read<Link>();
        var stops = chunk.ReadBufferLookup<Stop>();
        Check(!stops.Has(walker), "An entity without a buffer was found.");
        foreach (ref readonly var link in links)
          if (stops.TryFind(link.Target, out var buffer)) {
            found += buffer[^1].Value;
          }
      }
    }

    Check(found == 7, "A lookup reached the wrong buffer.");
    world.Destroy(walker);
  }

  private static void VerifyRelease(World world, Entity[] entities) {
    for (var index = 0; index < ENTITIES; index++)
      if (index % 2 == 0) {
        world.Destroy(entities[index]);
      }
      else {
        world.Add(entities[index], new Health(index));
        world.Remove<Stop>(entities[index]);
      }

    var statistics = world.GetStatistics();
    Check(statistics is { BufferBlockCount: 0, BufferBytes: 0, EntityCount: ENTITIES / 2 },
      "Buffers were not freed with their entities.");
  }

  private static void Check(bool condition, string message) {
    if (!condition) {
      throw new InvalidOperationException(message);
    }
  }

  private sealed class Extend(QueryBuffers<Stop> handle) : IWriteChunkWork {
    public void Execute(QueryWriteChunk chunk) {
      var buffers = chunk.WriteBuffers(handle);
      for (var row = 0; row < buffers.Count; row++) {
        var stops = buffers[row];
        for (var step = 0; step < 4; step++) stops.Add(new Stop(stops[^1].Value + 1));
      }
    }
  }
}

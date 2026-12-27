// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Numerics;
using static Roxy.Entities.AotSmoke.SmokeComponents;
using static Roxy.Entities.AotSmoke.SmokeSystems;

namespace Roxy.Entities.AotSmoke;

/// <summary>
///   Exercises lookups as a consumer: a system that writes the component of the entity each row names, and a
///   parallel one that reads it, over targets that have it and targets that do not.
/// </summary>
internal static class LookupSmoke {
  // Below this many chunks a parallel system runs on the calling thread alone.
  private const int PARALLEL_CHUNKS = 16;
  private const int SOURCES = 20_000;
  private const int WORKERS = 2;

  internal static void Run() {
    using var pool = new WorkerPool(WORKERS);
    using var world = new RuntimeBuilder().AddModule<SmokeModule>().UseWorkers(pool).Build().CreateWorld();
    // The first row of the archetype of the well is not the well, so a lookup that ignores the row is caught.
    var decoy = world.Create();
    world.Add(decoy, new Health(-1));
    world.Add<Player>(decoy);
    var well = world.Create();
    world.Add(well, new Health(SOURCES));
    world.Add<Player>(well);
    var dry = world.Create();
    for (var index = 0; index < SOURCES; index++) {
      var source = world.Create();
      world.Add(source, new Link(index % 2 == 0 ? well : dry));
      world.Add(source, new Position(Vector3.Zero));
      world.Add(source, new Velocity(Vector3.Zero));
    }

    Check(world.GetStatistics().ChunkCount >= PARALLEL_CHUNKS, "The World is too small to spread over the workers.");
    SiphonSystem.Prepare(world).Run(default);
    SurveySystem.Prepare(world).Run(default);

    using (var read = world.Read()) {
      Check(read.Get<Health>(well).Value == SOURCES / 2, "A lookup did not accumulate what every row wrote.");
      Check(read.Get<Health>(decoy).Value == -1, "A lookup wrote an entity that no row names.");
    }

    long taken = 0;
    long seen = 0;
    long players = 0;
    var query = world.Query().Read<Velocity>().Read<Position>().All<Link>().Prepare();
    using (var scope = query.Read()) {
      foreach (var chunk in scope) {
        foreach (var velocity in chunk.Read<Velocity>()) taken += (long)velocity.Value.X;
        foreach (var position in chunk.Read<Position>()) {
          seen += (long)position.Value.X;
          players += (long)position.Value.Y;
        }
      }
    }

    Check(taken == SOURCES / 2, "A target without the component was not told apart from one with it.");
    Check(seen == SOURCES / 2L * (SOURCES / 2), "A parallel system did not read the target of every row.");
    Check(players == SOURCES / 2, "A lookup did not tell which targets have a tag.");
  }

  private static void Check(bool condition, string message) {
    if (!condition) {
      throw new InvalidOperationException(message);
    }
  }
}

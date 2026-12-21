// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Numerics;
using static Roxy.Entities.AotSmoke.SmokeComponents;
using static Roxy.Entities.AotSmoke.SmokeSystems;

namespace Roxy.Entities.AotSmoke;

/// <summary>
///   Exercises a concurrent group as a consumer: three systems that touch different data run at the same time,
///   one of them recording commands, and a fourth that conflicts with the first runs after them. The World must
///   end as the same group in sequence leaves it.
/// </summary>
internal static class ConcurrentSmoke {
  private const int ENTITIES = 9000;
  private const int WORKERS = 2;

  internal static void Run() {
    var concurrent = RunGroup(true);
    var sequential = RunGroup(false);
    Check(concurrent == sequential, "A concurrent group did not end as the same group in sequence.");

    // Positions start at their index, rise by one and are then doubled.
    var expected = 2L * (ENTITIES - 1) * ENTITIES / 2 + 2L * ENTITIES;
    Check(concurrent.Positions == expected, "The batch that conflicts with the first did not run after it.");
    // Healths start at their index and are mended once: every tenth value records one new entity.
    Check(concurrent.Entities == ENTITIES + ENTITIES / 10, "The commands of the batch were not played back once.");
    Check(concurrent.Clocked == ENTITIES, "The system that writes a resource did not see every velocity.");
  }

  private static (long Positions, uint Entities, long Clocked) RunGroup(bool concurrently) {
    using var pool = new WorkerPool(WORKERS);
    var runtime = new RuntimeBuilder().AddModule<SmokeModule>().UseWorkers(pool).Build();
    using var world = runtime.CreateWorld();
    for (var index = 0; index < ENTITIES; index++) {
      var entity = world.Create();
      world.Add(entity, new Position(new Vector3(index, 0, 0)));
      world.Add(entity, new Velocity(Vector3.UnitX));
      world.Add(entity, new Health(index));
    }

    world.SetResource(new Speedometer());
    using (var schedule = world.Schedule()
             .Group("Simulation", group =>
             {
               if (concurrently) {
                 group.RunConcurrently();
               }

               group.Add<RiseSystem>().Add<MendSystem>().Add<ClockSystem>().Add<StretchSystem>();
             })
             .Build()) {
      schedule.Run();
    }

    long positions = 0;
    var query = world.Query().Read<Position>().Prepare();
    using (var scope = query.Read()) {
      foreach (var chunk in scope) {
        foreach (var position in chunk.Read<Position>()) positions += (long)position.Value.X;
      }
    }

    using var read = world.Read();
    return (positions, world.EntityCount, read.Resource<Speedometer>().Rows);
  }

  private static void Check(bool condition, string message) {
    if (!condition) {
      throw new InvalidOperationException(message);
    }
  }
}

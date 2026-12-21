// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Numerics;
using static Roxy.Entities.AotSmoke.SmokeComponents;
using static Roxy.Entities.AotSmoke.SmokeSystems;

namespace Roxy.Entities.AotSmoke;

/// <summary>
///   Exercises a schedule as a consumer: generated systems in two groups, with the entities one group spawns
///   through its command buffer reaching the next group.
/// </summary>
internal static class ScheduleSmoke {
  private const int ENTITIES = 1025;
  private const int SPAWN_HEALTH = 7;

  internal static void Run() {
    var runtime = new RuntimeBuilder().AddModule<SmokeModule>().Build();
    using var world = runtime.CreateWorld();
    var players = Populate(world);
    world.SetResource(new SpawnSettings { Health = SPAWN_HEALTH });
    world.SetResource(new Drift { Value = Vector3.UnitX });
    world.SetResource(new Census());
    world.SetResource(new Sample());
    // The sampling system is listed before the drift it declares it runs after; the schedule puts it after.
    using var schedule = world.Schedule()
      .Group("Simulation", static group => group.Add<ScheduledSpawnSystem>().Add<SampleSystem>().Add<DriftSystem>())
      .Group("Census", static group => group.Add<CensusSystem>())
      .Build();

    schedule.Run();
    // Every original entity drifted by one before it was sampled; sampled first, the sum would be zero.
    Check(Sampled(world) == ENTITIES, "The system that runs after the drift sampled the positions before it.");
    // The spawned entities exist once their group ended, so the next group already counts them.
    long expected = ENTITIES + players;
    Check(world.EntityCount == expected && Positions(world) == expected,
      "The second group did not see the entities the first group spawned.");

    // The application changes a resource between runs; the schedule itself knows nothing about time.
    world.SetResource(new Drift { Value = new Vector3(2, 0, 0) });
    schedule.Run();
    // Spawned entities are not players, so every run spawns the same number.
    expected += ENTITIES + 2L * players;
    Check(world.EntityCount == ENTITIES + 2L * players && Positions(world) == expected,
      "A second run of the schedule did not repeat the same work.");

    schedule.Run("Census");
    expected += ENTITIES + 2L * players;
    Check(world.EntityCount == ENTITIES + 2L * players && Positions(world) == expected,
      "Running one group must run only that group.");
    VerifyDrift(world, players);
  }

  private static int Populate(World world) {
    var players = 0;
    for (var index = 0; index < ENTITIES; index++) {
      var entity = world.Create();
      world.Add(entity, new Position(Vector3.Zero));
      if (index % 3 != 0) {
        continue;
      }

      world.Add<Player>(entity);
      players++;
    }

    return players;
  }

  private static long Positions(World world) {
    using var read = world.Read();
    return read.Resource<Census>().Positions;
  }

  private static long Sampled(World world) {
    using var read = world.Read();
    return read.Resource<Sample>().Sum;
  }

  // Original entities drifted by 1 and then by 2. Each spawn copies the position its player had before the
  // drift of that run, and is then moved by the drifts of the following runs only.
  private static void VerifyDrift(World world, int players) {
    var query = world.Query().Read<Position>().Prepare();
    long sum = 0;
    using (var scope = query.Read()) {
      foreach (var chunk in scope) {
        foreach (var position in chunk.Read<Position>()) sum += (long)position.Value.X;
      }
    }

    // Originals end at 3. First-run spawns start at 0 and drift by 2; second-run spawns start at 1 and stay.
    var expected = 3L * ENTITIES + 2L * players + players;
    Check(sum == expected, "Positions do not match the drift applied by the scheduled runs.");
  }

  private static void Check(bool condition, string message) {
    if (!condition) {
      throw new InvalidOperationException(message);
    }
  }
}

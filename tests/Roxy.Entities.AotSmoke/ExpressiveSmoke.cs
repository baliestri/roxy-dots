// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Numerics;
using static Roxy.Entities.AotSmoke.SmokeComponents;
using static Roxy.Entities.AotSmoke.SmokeSystems;

namespace Roxy.Entities.AotSmoke;

/// <summary>
///   Exercises the expressive queries as a consumer, in one schedule: a system with an optional component, a
///   component disabled through the command buffer of a group, and a system that only runs over the chunks another
///   group wrote.
/// </summary>
internal static class ExpressiveSmoke {
  private const int ENTITIES = 1025;
  private const int HEALTH = 100;

  internal static void Run() {
    var runtime = new RuntimeBuilder().AddModule<SmokeModule>().Build();
    using var world = runtime.CreateWorld();
    var entities = Populate(world, out var movers, out var shielded);
    world.SetResource(new Tracked());
    using var schedule = world.Schedule()
      .Group("Simulation", static group => group.Add<PushSystem>().Add<HitSystem>().Add<BreakSystem>())
      .Group("Tracking", static group => group.Add<TrackSystem>())
      .Build();

    // First run: every chunk is new to the tracking system, and every shield absorbs.
    schedule.Run();
    Verify(world, entities, ENTITIES, shielded * (HEALTH - 1L) + (ENTITIES - shielded) * (HEALTH - 10L), shielded,
      "first");

    // Second run: only the chunks of the entities that moved are tracked again. The shields absorb a second
    // hit and are then disabled by the commands the group recorded.
    schedule.Run();
    Verify(world, entities, ENTITIES + movers, shielded * (HEALTH - 2L) + (ENTITIES - shielded) * (HEALTH - 20L), 0,
      "second");

    // Third run: a disabled shield is an absent one, so every entity takes the whole hit and nothing breaks.
    var recorded = world.GetStatistics().CommandsRecorded;
    schedule.Run();
    Verify(world, entities, ENTITIES + 2L * movers,
      shielded * (HEALTH - 12L) + (ENTITIES - shielded) * (HEALTH - 30L), 0, "third");
    Check(world.GetStatistics().CommandsRecorded == recorded, "A disabled shield was visited by the breaking system.");
  }

  private static Entity[] Populate(World world, out int movers, out int shielded) {
    var entities = new Entity[ENTITIES];
    movers = 0;
    shielded = 0;
    for (var index = 0; index < ENTITIES; index++) {
      var entity = world.Create();
      world.Add(entity, new Position(Vector3.Zero));
      world.Add(entity, new Health(HEALTH));
      if (index % 2 == 0) {
        world.Add(entity, new Velocity(Vector3.UnitX));
        movers++;
      }

      if (index % 3 == 0) {
        world.Add(entity, new Shield(0));
        shielded++;
      }

      entities[index] = entity;
    }

    return entities;
  }

  private static void Verify(World world, Entity[] entities, long tracked, long health, int enabledShields,
    string run) {
    using var read = world.Read();
    long sum = 0;
    var enabled = 0;
    var shields = 0;
    foreach (var entity in entities) {
      sum += read.Get<Health>(entity).Value;
      if (!read.Has<Shield>(entity)) {
        continue;
      }

      // Disabling keeps the component and its data on the entity.
      shields++;
      enabled += read.IsEnabled<Shield>(entity) ? 1 : 0;
    }

    Check(read.Resource<Tracked>().Rows == tracked, $"The {run} run tracked the wrong number of rows.");
    Check(sum == health, $"The {run} run left the wrong total health.");
    Check(enabled == enabledShields && shields * 3 >= ENTITIES, $"The {run} run left the wrong shields enabled.");
  }

  private static void Check(bool condition, string message) {
    if (!condition) {
      throw new InvalidOperationException(message);
    }
  }
}

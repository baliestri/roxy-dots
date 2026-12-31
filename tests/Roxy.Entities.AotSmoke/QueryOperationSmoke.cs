// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Numerics;
using static Roxy.Entities.AotSmoke.SmokeComponents;

namespace Roxy.Entities.AotSmoke;

/// <summary>
///   Exercises what a consumer asks of a whole query and changes through one: components that can be disabled, buffers
///   that leave their chunk, entities that wait for cleanup, and a change that is refused.
/// </summary>
internal static class QueryOperationSmoke {
  private const int ENTITIES = 3000;
  private readonly static Vector3 _speed = new(1, 2, 3);

  internal static void Run() {
    using var world = new RuntimeBuilder().AddModule<SmokeModule>().Build().CreateWorld();
    var hero = world.Create();
    world.Add<Player>(hero);
    var enemies = world.Query().All<Health>().Prepare();
    var shielded = world.Query().All<Shield>().Prepare();
    var players = world.Query().All<Player>().Prepare();
    Check(enemies.IsEmpty() && enemies.Count() == 0 && players.Single() == hero,
      "The World has one player and no enemy.");

    var entities = new Entity[ENTITIES];
    for (var index = 0; index < ENTITIES; index++) {
      entities[index] = world.Create();
      world.Add(entities[index], new Health(index));
      if (index % 3 == 0) {
        world.Add(entities[index], new Position(default));
      }
    }

    VerifyValues(world, enemies, shielded, entities);
    VerifyRefusal(world, enemies, entities);
    VerifyBuffers(world, enemies, entities);
    VerifyCleanup(world, enemies);
    Check(players.Single() == hero && world.EntityCount == 1, "Only the player must be left.");
  }

  private static void VerifyValues(World world, PreparedQuery enemies, PreparedQuery shielded, Entity[] entities) {
    world.Add(enemies, new Shield(7));
    using (var write = world.Write()) {
      for (var index = 0; index < ENTITIES; index += 2) write.SetEnabled<Shield>(entities[index], false);
    }

    Check(enemies.Count() == ENTITIES && shielded.Count() == ENTITIES / 2, "A disabled component must not count.");
    world.Add(shielded, new Velocity(_speed));
    using var read = world.Read();
    for (var index = 0; index < ENTITIES; index++) {
      Check(read.Get<Health>(entities[index]).Value == index && read.Get<Shield>(entities[index]).Absorbed == 7,
        "An entity lost a value when it moved.");
      Check(read.IsEnabled<Shield>(entities[index]) == (index % 2 == 1), "An entity lost its enabled state.");
      Check(read.Has<Velocity>(entities[index]) == (index % 2 == 1), "The wrong entities were changed.");
    }
  }

  private static void VerifyRefusal(World world, PreparedQuery enemies, Entity[] entities) {
    try {
      world.Remove<Velocity>(enemies);
    }
    catch (InvalidOperationException) {
      Check(world.Query().All<Velocity>().Prepare().Count() == ENTITIES / 2, "A refused change changed something.");
      using var read = world.Read();
      Check(read.Get<Velocity>(entities[1]).Value == _speed, "A refused change lost a value.");
      return;
    }

    throw new InvalidOperationException("Half of the entities have nothing to remove.");
  }

  private static void VerifyBuffers(World world, PreparedQuery enemies, Entity[] entities) {
    world.AddBuffer(enemies, [new Stop(1), new Stop(2), new Stop(3)]);
    Check(world.GetStatistics().BufferBlockCount == ENTITIES, "Each entity must have its own elements.");
    world.Add<Player>(world.Query().All<Position>().All<Stop>().Prepare());
    using (var read = world.Read()) {
      foreach (var entity in entities)
        Check(read.GetBuffer<Stop>(entity).AsReadOnlySpan() is [{ Value: 1 }, { Value: 2 }, { Value: 3 }],
          "A buffer changed when its entity moved.");
    }

    world.Remove<Player>(world.Query().All<Position>().All<Stop>().Prepare());
    world.Remove<Stop>(enemies);
    Check(world.GetStatistics().BufferBlockCount == 0, "A buffer that was removed kept its block.");
  }

  private static void VerifyCleanup(World world, PreparedQuery enemies) {
    var sockets = world.Query().All<CleanupSmoke.Socket>().Prepare();
    world.Add(world.Query().All<Position>().Prepare(), new CleanupSmoke.Socket(1));
    world.Destroy(enemies);
    Check(enemies.IsEmpty() && sockets.Count() == ENTITIES / 3, "Entities with something to clean up must wait.");
    Check(world.GetStatistics().AwaitingCleanupCount == ENTITIES / 3, "The entities that wait are not counted.");
    world.Remove<CleanupSmoke.Socket>(sockets);
    Check(sockets.IsEmpty() && world.GetStatistics().AwaitingCleanupCount == 0, "An entity was not freed.");
  }

  private static void Check(bool condition, string message) {
    if (!condition) {
      throw new InvalidOperationException(message);
    }
  }
}

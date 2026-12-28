// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Numerics;
using static Roxy.Entities.AotSmoke.SmokeComponents;
using static Roxy.Entities.AotSmoke.SmokeSystems;

namespace Roxy.Entities.AotSmoke;

/// <summary>Exercises the generated module and runners as a consumer, through the public API only.</summary>
internal static class GeneratedSmoke {
  private const int ENTITIES = 1025;

  internal static void Run() {
    var runtime = new RuntimeBuilder().AddModule<SmokeModule>().Build();
    Check(runtime.Components.Count == 15 &&
          runtime.Components.Contains<Position>() &&
          runtime.Components.Contains<Shield>() &&
          runtime.Components.Contains<Player>() &&
          runtime.Components.Contains<Value<int>>() &&
          !runtime.Components.Contains<Value<long>>(), "Generated module registration failed.");
    using var world = runtime.CreateWorld();
    // Prepared before any archetype exists; archetypes created later must be bound incrementally.
    var move = MoveSystem.Prepare(world);
    var heal = HealPlayersSystem.Prepare(world);
    var sum = SumValuesSystem.Prepare(world);
    var entities = Populate(world);
    var step = new Step(2);
    move.Run(new MoveSystem(1), in step);
    move.Run(new MoveSystem(3), in step);
    heal.Run(default, new Health(10));
    var total = new long[1];
    sum.Run(new SumValuesSystem(total));
    Verify(world, entities, total[0]);
    VerifyConflict(world, move, in step);
    foreach (var entity in entities) world.Destroy(entity);
    Check(world.EntityCount == 0 && world.GetStatistics().ActivePayloadBytes == 0,
      "Generated scenario leaked native payloads.");
  }

  private static Entity[] Populate(World world) {
    var entities = new Entity[ENTITIES];
    for (var index = 0; index < entities.Length; index++) {
      var entity = world.Create();
      world.Add(entity, new Position(new Vector3(index, 0, 0)));
      world.Add(entity, new Velocity(Vector3.UnitX));
      world.Add(entity, new Health(1));
      world.Add(entity, new Value<int>(index));
      switch (index % 3) {
        case 0:
          world.Add<Player>(entity);
          break;
        case 1:
          world.Add<Player>(entity);
          world.Add<Constructed>(entity);
          break;
      }

      entities[index] = entity;
    }

    return entities;
  }

  private static void Verify(World world, Entity[] entities, long total) {
    using var read = world.Read();
    for (var index = 0; index < entities.Length; index++) {
      // Two runs with scales 1 and 3 and a step of 2 move every entity by 8.
      Check(read.Get<Position>(entities[index]).Value == new Vector3(index + 8, 0, 0),
        "Generated runner missed or repeated a row.");
      Check(read.Get<Health>(entities[index]).Value == (index % 3 == 0 ? 11 : 1),
        "Generated filters selected the wrong rows.");
    }

    Check(total == (long)ENTITIES * (ENTITIES - 1) / 2, "Generated runner over a closed generic column failed.");
  }

  private static void VerifyConflict(World world, MoveSystem.Runner move, in Step step) {
    using var read = world.Read();
    var blocked = false;
    try {
      move.Run(default, in step);
    }
    catch (InvalidOperationException) {
      blocked = true;
    }

    Check(blocked, "A writing runner must conflict with an active read scope.");
  }

  private static void Check(bool condition, string message) {
    if (!condition) {
      throw new InvalidOperationException(message);
    }
  }
}

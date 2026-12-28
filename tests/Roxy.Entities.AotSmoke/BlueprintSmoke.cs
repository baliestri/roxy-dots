// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Numerics;
using static Roxy.Entities.AotSmoke.SmokeComponents;

namespace Roxy.Entities.AotSmoke;

/// <summary>
///   Exercises blueprints as a consumer: entities created one by one, with defaults and with given values, and many
///   at once, filled in chunk by chunk.
/// </summary>
internal static class BlueprintSmoke {
  private const int ENTITIES = 5000;

  internal static void Run() {
    using var world = new RuntimeBuilder().AddModule<SmokeModule>().Build().CreateWorld();
    var archetypes = world.GetStatistics().ArchetypeCount;
    var blueprint = world.Blueprint()
      .Add<Player>()
      .Add(new Health(7))
      .Add<Position>()
      .AddDisabled(new Shield(3))
      .Prepare();
    var one = blueprint.Create();
    var other = blueprint.Create(new Position(Vector3.One), new Health(8));
    Check(world.GetStatistics().ArchetypeCount == archetypes + 1, "A blueprint must create only its own archetype.");
    VerifyOne(world, one, 7, Vector3.Zero);
    VerifyOne(world, other, 8, Vector3.One);
    VerifyRefusals(world, blueprint);
    VerifyMany(world, blueprint);
  }

  private static void VerifyOne(World world, Entity entity, int health, Vector3 position) {
    using var read = world.Read();
    Check(read.Has<Player>(entity) && read.Get<Health>(entity).Value == health &&
          read.Get<Position>(entity).Value == position && read.Get<Shield>(entity).Absorbed == 3 &&
          !read.IsEnabled<Shield>(entity), "An entity did not start with the values of its blueprint.");
  }

  private static void VerifyRefusals(World world, EntityBlueprint blueprint) {
    var refused = 0;
    try {
      blueprint.Create(new Velocity(Vector3.One));
    }
    catch (InvalidOperationException) {
      refused++;
    }

    try {
      blueprint.Create(new Health(1), new Health(2));
    }
    catch (ArgumentException) {
      refused++;
    }

    Check(refused == 2 && world.EntityCount == 2, "A blueprint accepted values it has no place for.");
  }

  private static void VerifyMany(World world, EntityBlueprint blueprint) {
    var filled = 0;
    using (var created = blueprint.CreateMany(ENTITIES)) {
      foreach (var chunk in created) {
        var health = chunk.Write<Health>();
        for (var row = 0; row < health.Length; row++) health[row] = new Health(filled++);
      }
    }

    Check(filled == ENTITIES && world.EntityCount == ENTITIES + 2, "The wrong number of entities was created.");
    long sum = 0;
    using (var scope = world.Query().Read<Health>().Prepare().Read()) {
      foreach (var chunk in scope) {
        foreach (var health in chunk.Read<Health>()) sum += health.Value;
      }
    }

    Check(sum == ENTITIES * (ENTITIES - 1L) / 2 + 7 + 8, "The entities created together have wrong values.");
  }

  private static void Check(bool condition, string message) {
    if (!condition) {
      throw new InvalidOperationException(message);
    }
  }
}

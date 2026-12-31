// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Numerics;
using static Roxy.Entities.AotSmoke.SmokeComponents;
using static Roxy.Entities.AotSmoke.SmokeSystems;

namespace Roxy.Entities.AotSmoke;

/// <summary>
///   Exercises deferred entity creation and World resources as a consumer: a generated runner records creations
///   while it reads and writes resources, and playback creates the entities afterwards.
/// </summary>
internal static class SpawnSmoke {
  private const int ENTITIES = 1025;
  private const int SPAWN_HEALTH = 7;

  internal static void Run() {
    var runtime = new RuntimeBuilder().AddModule<SmokeModule>().Build();
    using var world = runtime.CreateWorld();
    var players = Populate(world);
    var spawn = SpawnSystem.Prepare(world);
    using var commands = world.CreateCommandBuffer();
    VerifyMissingResource(spawn, commands);
    world.SetResource(new SpawnSettings { Health = SPAWN_HEALTH });
    world.SetResource(new SpawnStatistics());

    spawn.Run(new SpawnSystem(commands));

    // Nothing is created during the run; the creations are only recorded.
    Check(world.EntityCount == ENTITIES, "Recorded creations must not create entities before playback.");
    var archetypes = world.GetStatistics().ArchetypeCount;
    var result = commands.Playback();
    Check(world.GetStatistics().ArchetypeCount == archetypes + 1,
      "A recorded creation must go straight to the archetype with all its components.");
    Check(result.Succeeded && result.AppliedCount == players * 3, "Playback of recorded creations failed.");
    Check(world.EntityCount == ENTITIES + players, "Playback created the wrong number of entities.");
    VerifySpawned(world, players);
    VerifyResolution(world);
    VerifyReferences(world);
    Check(world.RemoveResource<SpawnSettings>() && world.RemoveResource<SpawnStatistics>() &&
          world.GetStatistics() is { ResourceCount: 0, ResourceBytes: 0 }, "Resources were not released.");
  }

  private static int Populate(World world) {
    var players = 0;
    for (var index = 0; index < ENTITIES; index++) {
      var entity = world.Create();
      world.Add(entity, new Position(new Vector3(index, 0, 0)));
      if (index % 3 != 0) {
        continue;
      }

      world.Add<Player>(entity);
      players++;
    }

    return players;
  }

  private static void VerifyMissingResource(SpawnSystem.Runner spawn, CommandBuffer commands) {
    var rejected = false;
    try {
      spawn.Run(new SpawnSystem(commands));
    }
    catch (InvalidOperationException) {
      rejected = true;
    }

    Check(rejected && commands.GetStatistics().Count == 0,
      "A run without its resources must fail before the first row.");
  }

  private static void VerifySpawned(World world, int players) {
    var spawned = world.Query().Read<Health>().Read<Position>().Prepare();
    long health = 0;
    var count = 0;
    using (var scope = spawned.Read()) {
      foreach (var chunk in scope) {
        count += chunk.Count;
        foreach (var value in chunk.Read<Health>()) health += value.Value;
      }

      Check(scope.Resource<SpawnStatistics>().Spawned == players, "The written resource missed rows.");
    }

    Check(count == players && health == (long)players * SPAWN_HEALTH,
      "Spawned entities did not receive the recorded components.");
  }

  private static void VerifyResolution(World world) {
    using var commands = world.CreateCommandBuffer();
    var deferred = commands.Create();
    commands.Add(deferred, new Health(1));
    commands.Destroy(deferred);
    var before = world.EntityCount;
    Check(!commands.TryResolve(deferred, out var _), "A creation must not resolve before playback.");
    Check(commands.Playback().Succeeded && commands.TryResolve(deferred, out var entity) &&
          !world.Exists(entity) && world.EntityCount == before,
      "A deferred entity destroyed in the same playback must resolve to a dead handle.");
  }

  // The mappers of the module replace what stands for the leader, wherever generated code reaches it.
  private static void VerifyReferences(World world) {
    using var commands = world.CreateCommandBuffer();
    commands.Create();
    var leader = commands.Create();
    var follower = commands.Create();
    var reference = commands.Reference(leader);
    commands.Add(follower, new Squad(reference));
    commands.Add(follower, new Value<Entity>(commands.Reference(follower)));
    commands.AddBuffer(follower, [new Contact(reference), new Contact(reference)]);
    commands.AppendToBuffer(follower, new Contact(commands.Reference(follower)));
    Check(!world.Exists(reference) && commands.Playback().Succeeded, "Playback of recorded references failed.");

    var created = commands.Resolve(leader);
    var self = commands.Resolve(follower);
    using var read = world.Read();
    var contacts = read.GetBuffer<Contact>(self);
    Check(world.Exists(created) && read.Get<Squad>(self).AllAre(created) &&
          read.Get<Value<Entity>>(self).Data == self &&
          contacts.Length == 3 && contacts[1].Target == created && contacts[2].Target == self,
      "Playback did not replace the references with the entities it created.");
  }

  private static void Check(bool condition, string message) {
    if (!condition) {
      throw new InvalidOperationException(message);
    }
  }
}

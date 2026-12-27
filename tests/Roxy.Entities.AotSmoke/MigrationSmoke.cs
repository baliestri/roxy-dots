// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Buffers;
using System.Runtime.InteropServices;
using Roxy.Entities.Serialization;

namespace Roxy.Entities.AotSmoke;

/// <summary>
///   Restores a snapshot of an older version of a game: a renamed, a converted and a dropped component, and a converted
///   resource, with chunks that no longer fit the current layout.
/// </summary>
internal static class MigrationSmoke {
  private const int ENTITIES = 1500;
  private const ulong OLD_LAYOUT = 1;
  private const ulong NEW_LAYOUT = 2;

  internal static void Run() {
    var old = new RuntimeBuilder()
      .RegisterComponent<Speed>("Velocity", OLD_LAYOUT)
      .RegisterComponent<HealthV1>("Health", OLD_LAYOUT)
      .RegisterComponent<Mana>("Mana", OLD_LAYOUT)
      .RegisterResource<LeaderV1>("Leader", OLD_LAYOUT)
      .Build();
    using var source = old.CreateWorld();
    var leader = Populate(source);
    var buffer = new ArrayBufferWriter<byte>();
    WorldSnapshot.Write(source, buffer);

    var current = new RuntimeBuilder()
      .RegisterComponent<Speed>("Speed", OLD_LAYOUT)
      .RenameComponent<Speed>("Velocity")
      .RegisterComponent<Health>("Health", NEW_LAYOUT)
      .MigrateComponent<HealthV1, Health>("Health", OLD_LAYOUT)
      .MapEntityReferences(static (ref Health health, EntityReferenceMap map) =>
        health.LastHitBy = map.Map(health.LastHitBy))
      .DropComponent("Mana")
      .RegisterResource<Leader>("Leader", NEW_LAYOUT)
      .MigrateResource<LeaderV1, Leader>("Leader", OLD_LAYOUT)
      .MapEntityReferences(static (ref Leader value, EntityReferenceMap map) =>
        value.Entity = map.Map(value.Entity))
      .Build();
    using var target = current.CreateWorld();
    WorldSnapshot.Read(target, buffer.WrittenSpan);

    Check(target.EntityCount == ENTITIES, "A migrated snapshot lost entities.");
    Check(target.GetStatistics().ChunkCount > source.GetStatistics().ChunkCount,
      "Chunks that no longer fit must be split.");
    Verify(target, leader);
    VerifyRefusal(buffer.WrittenSpan);
  }

  private static Entity Populate(World world) {
    var leader = default(Entity);
    var last = default(Entity);
    for (var index = 0; index < ENTITIES; index++) {
      var entity = world.Create();
      leader = index == 0 ? entity : leader;
      last = entity;
      world.Add(entity, new Speed { Value = index });
      world.Add(entity, new HealthV1 { Value = index, LastHitBy = leader });
      world.Add(entity, new Mana { Value = index });
      if (index % 3 == 0) {
        using var write = world.Write();
        write.SetEnabled<HealthV1>(entity, false);
      }
    }

    world.SetResource(new LeaderV1 { Entity = leader });
    using var read = world.Read();
    Check(read.Get<Mana>(leader).Value == 0 && read.Get<Mana>(last).Value == ENTITIES - 1,
      "The component to drop was not saved.");
    return leader;
  }

  private static void Verify(World world, Entity savedLeader) {
    Entity leader;
    using (var resources = world.Read()) {
      var value = resources.Resource<Leader>();
      leader = value.Entity;
      Check(world.Exists(leader) && leader.Index == savedLeader.Index && value.Rank == 1,
        "A converted resource has the wrong value.");
    }

    var rows = 0;
    var enabled = 0;
    using var query = world.Query().Read<Speed>().Read<Health>().Prepare().Read();
    foreach (var chunk in query) {
      var speeds = chunk.Read<Speed>();
      var healths = chunk.Read<Health>();
      for (var row = 0; row < chunk.Count; row++) {
        var health = healths[row];
        rows++;
        enabled += chunk.Matches(row) ? 1 : 0;
        Check(health.Current == speeds[row].Value && health.Max == 100 && health.LastHitBy == leader &&
              chunk.Matches(row) == (health.Current % 3 != 0), "A converted component has the wrong value.");
      }
    }

    Check(rows == ENTITIES && enabled == ENTITIES - ENTITIES / 3, "A migrated snapshot has the wrong rows.");
  }

  private static void VerifyRefusal(ReadOnlySpan<byte> snapshot) {
    using var target = new RuntimeBuilder().RegisterComponent<Health>("Health", NEW_LAYOUT).Build().CreateWorld();
    try {
      WorldSnapshot.Read(target, snapshot);
    }
    catch (InvalidOperationException) {
      return;
    }

    throw new InvalidOperationException("A snapshot that nothing migrates must be refused.");
  }

  private static void Check(bool condition, string message) {
    if (!condition) {
      throw new InvalidOperationException(message);
    }
  }

  [Component]
  internal struct Speed : IComponent {
    public int Value;
  }

  [Component]
  [StructLayout(LayoutKind.Sequential)]
  internal struct HealthV1 : IEnableableComponent, IMigratesTo<Health> {
    public Entity LastHitBy;
    public int Value;

    public readonly Health Migrate()
      => new() { Current = Value, Max = 100, LastHitBy = LastHitBy };
  }

  [Component]
  [StructLayout(LayoutKind.Sequential)]
  internal struct Health : IEnableableComponent {
    public long Current;
    public long Max;
    public Entity LastHitBy;
  }

  [Component]
  internal struct Mana : IComponent {
    public int Value;
  }

  private struct LeaderV1 : IMigratesTo<Leader> {
    public Entity Entity;

    public readonly Leader Migrate()
      => new() { Rank = 1, Entity = Entity };
  }

  [StructLayout(LayoutKind.Sequential)]
  private struct Leader {
    public long Rank;
    public Entity Entity;
  }
}

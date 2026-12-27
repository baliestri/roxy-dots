// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Buffers;
using System.Runtime.InteropServices;
using Roxy.Entities.Serialization;

namespace Roxy.Entities.AotSmoke;

/// <summary>
///   Restores a snapshot of an older version of a game: a renamed, a converted and a dropped component, and a converted
///   and a dropped resource, with chunks that no longer fit the current layout.
/// </summary>
internal static class MigrationSmoke {
  private const int ENTITIES = 1500;

  // What the generator computes for the fields of HealthV1 and LeaderV1. A hash that changes makes saves unreadable.
  private const ulong OLD_HEALTH = 0x6195F3837D0733C9UL;
  private const ulong OLD_LEADER = 0x482374BDA28B9D68UL;
  private const ulong CURRENT_LAYOUT = 1;

  internal static void Run() {
    var old = new RuntimeBuilder()
      .RegisterComponent<Speed>("Velocity")
      .RegisterComponent<SavedHealth>("Health", OLD_HEALTH)
      .RegisterComponent<Mana>("Mana")
      .RegisterResource<LeaderV1>("Leader", OLD_LEADER)
      .RegisterResource<int>("Weather")
      .Build();
    using var source = old.CreateWorld();
    var leader = Populate(source);
    var buffer = new ArrayBufferWriter<byte>();
    WorldSnapshot.Write(source, buffer);

    var chunks = source.GetStatistics().ChunkCount;
    Restore(new RuntimeBuilder().AddModule<SmokeModule>().Build(), buffer.WrittenSpan, leader, chunks);
    Restore(DeclareByHand(), buffer.WrittenSpan, leader, chunks);
    VerifyRefusal(buffer.WrittenSpan);
  }

  private static Runtime DeclareByHand()
    => new RuntimeBuilder()
      .RegisterComponent<Speed>("Speed")
      .RenameComponent<Speed>("Velocity")
      .RegisterComponent<Health>("Health", CURRENT_LAYOUT)
      .MigrateComponent<HealthV1, Health>("Health", OLD_HEALTH)
      .MapEntityReferences(static (ref Health health, EntityReferenceMap map) =>
        health.LastHitBy = map.Map(health.LastHitBy))
      .DropComponent("Mana")
      .DropResource("Weather")
      .RegisterResource<Leader>("Leader", CURRENT_LAYOUT)
      .MigrateResource<LeaderV1, Leader>("Leader", OLD_LEADER)
      .MapEntityReferences(static (ref Leader value, EntityReferenceMap map) =>
        value.Entity = map.Map(value.Entity))
      .Build();

  private static void Restore(Runtime runtime, ReadOnlySpan<byte> snapshot, Entity leader, int savedChunks) {
    using var target = runtime.CreateWorld();
    WorldSnapshot.Read(target, snapshot);
    Check(target.EntityCount == ENTITIES, "A migrated snapshot lost entities.");
    Check(target.GetStatistics().ChunkCount > savedChunks, "Chunks that no longer fit must be split.");
    Verify(target, leader);
  }

  private static Entity Populate(World world) {
    var leader = default(Entity);
    var last = default(Entity);
    for (var index = 0; index < ENTITIES; index++) {
      var entity = world.Create();
      leader = index == 0 ? entity : leader;
      last = entity;
      world.Add(entity, new Speed { Value = index });
      world.Add(entity, new SavedHealth { Value = index, LastHitBy = leader });
      world.Add(entity, new Mana { Value = index });
      if (index % 3 == 0) {
        using var write = world.Write();
        write.SetEnabled<SavedHealth>(entity, false);
      }
    }

    world.SetResource(new LeaderV1 { Entity = leader });
    world.SetResource(ENTITIES);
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
    using var target = new RuntimeBuilder().RegisterComponent<Health>("Health", CURRENT_LAYOUT).Build().CreateWorld();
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
  [FormerName("Velocity")]
  internal struct Speed : IComponent {
    public int Value;
  }

  // The component of the old version, which only writes the snapshot.
  [Component]
  [StructLayout(LayoutKind.Sequential)]
  internal struct SavedHealth : IEnableableComponent {
    public Entity LastHitBy;
    public int Value;
  }

  [FormerName("Health")]
  [StructLayout(LayoutKind.Sequential)]
  internal struct HealthV1 : IMigratesTo<Health> {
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

  [FormerName("Leader")]
  internal struct LeaderV1 : IMigratesTo<Leader> {
    public Entity Entity;

    public readonly Leader Migrate()
      => new() { Rank = 1, Entity = Entity };
  }

  [StructLayout(LayoutKind.Sequential)]
  internal struct Leader {
    public long Rank;
    public Entity Entity;
  }
}

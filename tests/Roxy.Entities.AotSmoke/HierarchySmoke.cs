// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Roxy.Entities.Serialization;
using Roxy.Entities.Transforms;

namespace Roxy.Entities.AotSmoke;

/// <summary>
///   Exercises the transform package as a consumer: a parallel system that creates tanks with a turret and a weapon in one
///   command buffer, a tank that moves, one that is cloned, and one that is destroyed, a weapon that survives it, and a
///   snapshot taken before the system saw the change.
/// </summary>
internal static partial class HierarchySmoke {
  private const int TANKS = 5000;
  private const int WORKERS = 2;

  internal static void Run() {
    using var pool = new WorkerPool(WORKERS);
    var runtime = new RuntimeBuilder().AddModule<TransformModule>().AddModule<SmokeModule>().UseWorkers(pool).Build();
    using var world = runtime.CreateWorld();
    for (var index = 0; index < TANKS; index++) world.Add(world.Create(), new TankOrder(index));
    using var schedule = world.Schedule()
      .Group("Simulation", static group => group.Add<OrderTanks>())
      .Group("Transforms", static group => group.Add<TransformSystem>())
      .Build();

    schedule.Run();
    Check(world.EntityCount == 3 * TANKS, "The tanks were not created.");
    // Each weapon is one above and one ahead of the tank it hangs from through the turret.
    VerifyWeapons(world, 0);

    var tanks = FindTanks(world);
    using (var write = world.Write()) {
      foreach (var tank in tanks) write.Get<LocalTransform>(tank).Position.Y += 10;
    }

    schedule.Run("Transforms");
    VerifyWeapons(world, 10);

    VerifyClone(world, tanks[0], schedule);

    var weapon = WeaponOf(world, tanks[0]);
    world.Destroy(tanks[0]);
    world.Destroy(tanks[1]);
    VerifySnapshot(runtime, world);
    schedule.Run("Transforms");
    VerifyDestroyed(world);
    Check(world.Exists(weapon), "The weapon must survive its tank.");
    VerifyWeapons(world, 10);

    VerifyCycle(world, tanks[2], schedule);
  }

  // The copy is destroyed again, with everything below it except its weapon, which survives and is destroyed by hand.
  private static void VerifyClone(World world, Entity tank, Schedule schedule) {
    var copy = world.Clone(tank);
    using (var write = world.Write()) {
      write.Get<LocalTransform>(copy).Position.X = -1;
    }

    schedule.Run("Transforms");
    var weapon = WeaponOf(world, copy);
    using (var read = world.Read()) {
      Check(read.Get<WorldTransform>(weapon).Value.Translation == new Vector3(-1, 11, 1),
        "The weapon of the copy does not follow it.");
    }

    Check(weapon != WeaponOf(world, tank) && world.EntityCount == 3 * TANKS + 3, "The tank was not cloned whole.");
    world.Destroy(copy);
    schedule.Run("Transforms");
    world.Destroy(weapon);
    Check(world.EntityCount == 3 * TANKS, "Destroying the copy left something behind.");
  }

  private static Entity[] FindTanks(World world) {
    var tanks = new List<Entity>();
    using var scope = world.Query().All<Child>().None<Parent>().None<AwaitingCleanup>().Prepare().Read();
    foreach (var chunk in scope) tanks.AddRange(chunk.Entities);
    return [.. tanks];
  }

  private static Entity WeaponOf(World world, Entity tank) {
    using var read = world.Read();
    var turret = read.GetBuffer<Child>(tank)[0].Value;
    return read.GetBuffer<Child>(turret)[0].Value;
  }

  private static void VerifyWeapons(World world, float height) {
    var seen = new HashSet<float>();
    using var scope = world.Query().Read<WorldTransform>().All<SurvivesParent>().Prepare().Read();
    foreach (var chunk in scope) {
      foreach (ref readonly var transform in chunk.Read<WorldTransform>()) {
        var position = transform.Value.Translation;
        Check(position == new Vector3(position.X, height + 1, 1) && seen.Add(position.X), "A weapon is out of place.");
      }
    }

    Check(seen.Count == TANKS, "A weapon is missing.");
  }

  private static void VerifySnapshot(Runtime runtime, World source) {
    var writer = new ArrayBufferWriter<byte>();
    WorldSnapshot.Write(source, writer);
    using var target = runtime.CreateWorld();
    WorldSnapshot.Read(target, writer.WrittenSpan);
    Check(target.GetStatistics().AwaitingCleanupCount == 2, "The snapshot lost the destroyed tanks.");
    TransformSystem.Prepare(target).Run();
    VerifyDestroyed(target);
    VerifyWeapons(target, 10);
  }

  private static void VerifyDestroyed(World world)
    => Check(world.GetStatistics() is { EntityCount: 3 * TANKS - 4, AwaitingCleanupCount: 0 },
      "Destroying a tank must destroy its turret and nothing else.");

  private static void VerifyCycle(World world, Entity tank, Schedule schedule) {
    var weapon = WeaponOf(world, tank);
    world.Add(tank, new Parent { Value = weapon });
    var reported = 0;
    try {
      schedule.Run("Transforms");
    }
    catch (HierarchyCycleException exception) {
      reported = exception.Entities.Count;
    }

    Check(reported == 4, "The cycle was not reported.");
    world.Remove<Parent>(tank);
    schedule.Run("Transforms");
    VerifyWeapons(world, 10);
  }

  private static void Check(bool condition, string message) {
    if (!condition) {
      throw new InvalidOperationException(message);
    }
  }

  [Component]
  internal readonly record struct TankOrder(float Position) : IComponent;

  /// <summary>Turns each order into a tank.</summary>
  [System]
  [Parallel]
  [SuppressMessage("ReSharper", "MemberCanBePrivate.Global",
    Justification = "Execute is the kernel contract a consumer declares; it stays public as in the documented form.")]
  internal readonly partial struct OrderTanks : ISystem {
    public void Execute(Entity order, in TankOrder tankOrder, CommandBuffer commands) {
      commands.Destroy(order);
      var tank = Spawn(commands, new Vector3(tankOrder.Position, 0, 0));
      var turret = Spawn(commands, Vector3.UnitY);
      commands.Add(turret, new Parent { Value = commands.Reference(tank) });
      var weapon = Spawn(commands, Vector3.UnitZ);
      commands.Add(weapon, new Parent { Value = commands.Reference(turret) });
      commands.Add<SurvivesParent>(weapon);
    }

    private static DeferredEntity Spawn(CommandBuffer commands, Vector3 position) {
      var entity = commands.Create();
      commands.Add(entity, LocalTransform.Identity with { Position = position });
      commands.Add<WorldTransform>(entity);
      return entity;
    }
  }
}

// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Runtime.InteropServices;
using Roxy.Entities.Transforms.Tests.Fixtures;

namespace Roxy.Entities.Transforms.Tests;

/// <summary>The system in a schedule, after generated systems that create whole hierarchies in one command buffer.</summary>
public sealed partial class ScheduleTests {
  private const int ORDERS = 3000;

  [Theory]
  [InlineData(false, false, false)]
  [InlineData(true, false, false)]
  [InlineData(true, true, false)]
  [InlineData(true, true, true)]
  public void A_system_creates_whole_hierarchies_in_one_buffer(bool parallel, bool withWorkers, bool concurrent) {
    using var workers = withWorkers ? new WorkerPool(3) : null;
    using var world = HierarchyWorld.Build(workers).CreateWorld();
    for (var index = 0; index < ORDERS; index++) world.Add(world.Create(), new TankOrder { Position = index });
    using var schedule = world.Schedule()
      .Group("Simulation", group => _ = parallel ? group.Add<SpawnTanksInParallel>() : group.Add<SpawnTanks>())
      .Group("Transforms", group => _ = concurrent
        ? group.RunConcurrently().Add<TransformSystem>()
        : group.Add<TransformSystem>())
      .Build();

    schedule.Run();

    Assert.Equal(4u * ORDERS, world.EntityCount);
    var positions = new List<Vector3>();
    var weapons = world.Query().Read<WorldTransform>().Read<Parent>().None<Child>().Prepare();
    using (var scope = weapons.Read()) {
      foreach (var chunk in scope) {
        foreach (ref readonly var transform in chunk.Read<WorldTransform>()) positions.Add(transform.Value.Translation);
      }
    }

    Assert.Equal(ORDERS, positions.Count);
    Assert.Equal(Enumerable.Range(0, ORDERS).Select(static index => new Vector3(index, 1, 1)),
      positions.OrderBy(static position => position.X));
  }

  [Fact]
  public void Flat_entities_and_hierarchies_have_the_same_bits_with_and_without_workers() {
    using var workers = new WorkerPool(3);
    var alone = Simulate(null);

    var shared = Simulate(workers);

    Assert.Equal(alone.Length, shared.Length);
    Assert.True(MemoryMarshal.AsBytes(alone).SequenceEqual(MemoryMarshal.AsBytes(shared)));
  }

  private static Matrix4x4[] Simulate(WorkerPool? workers) {
    using var hierarchy = new HierarchyWorld(workers);
    var random = new Random(11);
    var entities = new List<Entity>();
    for (var index = 0; index < 30_000; index++)
      entities.Add(hierarchy.Spawn(Next(random), index % 10 == 9 ? entities[index - 1 - random.Next(9)] : default));
    hierarchy.Run();
    for (var round = 0; round < 3; round++) {
      foreach (var entity in entities) hierarchy.Set(entity, Next(random));
      hierarchy.Run();
    }

    return entities.Select(entity => hierarchy.Get<WorldTransform>(entity).Value).ToArray();
  }

  private static LocalTransform Next(Random random)
    => new() {
      Position = new Vector3(random.NextSingle(), random.NextSingle(), random.NextSingle()),
      Rotation = Quaternion.Normalize(new Quaternion(random.NextSingle(), random.NextSingle(), random.NextSingle(), 1)),
      Scale = new Vector3(random.NextSingle(), random.NextSingle(), random.NextSingle())
    };

  private static void SpawnTank(CommandBuffer commands, float position) {
    var tank = Spawn(commands, new Vector3(position, 0, 0));
    var turret = Spawn(commands, Vector3.UnitY);
    commands.Add(turret, new Parent { Value = commands.Reference(tank) });
    var weapon = Spawn(commands, Vector3.UnitZ);
    commands.Add(weapon, new Parent { Value = commands.Reference(turret) });
  }

  private static DeferredEntity Spawn(CommandBuffer commands, Vector3 position) {
    var entity = commands.Create();
    commands.Add(entity, LocalTransform.Identity with { Position = position });
    commands.Add<WorldTransform>(entity);
    return entity;
  }

  [System]
  [SuppressMessage("ReSharper", "MemberCanBePrivate.Global",
    Justification = "Execute is the kernel contract a consumer declares; it stays public as in the documented form.")]
  internal readonly partial struct SpawnTanks : ISystem {
    public void Execute(in TankOrder order, CommandBuffer commands)
      => SpawnTank(commands, order.Position);
  }

  [System]
  [Parallel]
  [SuppressMessage("ReSharper", "MemberCanBePrivate.Global",
    Justification = "Execute is the kernel contract a consumer declares; it stays public as in the documented form.")]
  internal readonly partial struct SpawnTanksInParallel : ISystem {
    public void Execute(in TankOrder order, CommandBuffer commands)
      => SpawnTank(commands, order.Position);
  }
}

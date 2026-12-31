// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Numerics;
using Roxy.Entities.Transforms.Tests.Fixtures;
using static Roxy.Entities.Transforms.Tests.Fixtures.HierarchyWorld;

namespace Roxy.Entities.Transforms.Tests;

/// <summary>A hierarchy is cloned with its root, as the last run of the system left it.</summary>
public sealed class CloneTests {
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void Cloning_the_root_clones_everything_below_it(bool recorded) {
    using var hierarchy = new HierarchyWorld();
    var world = hierarchy.World;
    var tank = hierarchy.Spawn(At(10));
    var turret = hierarchy.Spawn(At(0, 1), tank);
    var weapon = hierarchy.Spawn(At(0, 0, 1), turret);
    world.Add<SurvivesParent>(weapon);
    var wheels = new Entity[4];
    for (var index = 0; index < wheels.Length; index++) wheels[index] = hierarchy.Spawn(At(index), tank);
    hierarchy.RunAndVerify();

    var copy = Clone(world, tank, recorded);

    Assert.Equal(14u, world.EntityCount);
    Assert.False(hierarchy.Has<Child>(copy));
    Assert.False(hierarchy.Has<Parent>(copy));
    // Its members have the world transforms of the source until the system runs.
    Assert.Equal(new Vector3(10, 0, 0), hierarchy.PositionOf(copy));
    hierarchy.Set(copy, At(20));
    hierarchy.RunAndVerify();

    Assert.Equal([turret, .. wheels], hierarchy.ChildrenOf(tank));
    var children = hierarchy.ChildrenOf(copy);
    Assert.Equal(5, children.Length);
    var copiedTurret = Assert.Single(children, hierarchy.Has<Child>);
    var copiedWeapon = Assert.Single(hierarchy.ChildrenOf(copiedTurret));
    Assert.True(hierarchy.Has<SurvivesParent>(copiedWeapon));
    Assert.Equal(new Vector3(20, 1, 1), hierarchy.PositionOf(copiedWeapon));
    Assert.Equal(new Vector3(10, 1, 1), hierarchy.PositionOf(weapon));
    Assert.Equal([20f, 20f, 21f, 22f, 23f], children.Select(child => hierarchy.PositionOf(child).X).Order());
  }

  [Fact]
  public void The_copy_and_the_source_are_destroyed_on_their_own() {
    using var hierarchy = new HierarchyWorld();
    var world = hierarchy.World;
    var chain = hierarchy.SpawnChain(4, At(1));
    hierarchy.Run();
    var copy = world.Clone(chain[0]);
    hierarchy.RunAndVerify();
    world.Destroy(chain[0]);
    hierarchy.RunAndVerify();
    Assert.Equal(4u, world.EntityCount);
    Assert.DoesNotContain(chain, world.Exists);
    Assert.True(world.Exists(copy));
    world.Destroy(copy);
    hierarchy.RunAndVerify();
    Assert.Equal(0u, world.EntityCount);
    Assert.Equal(0u, hierarchy.AwaitingCleanup);
  }

  [Fact]
  public void A_member_cloned_alone_becomes_another_child_of_the_same_parent() {
    using var hierarchy = new HierarchyWorld();
    var world = hierarchy.World;
    var tank = hierarchy.Spawn(At(10));
    var turret = hierarchy.Spawn(At(0, 1), tank);
    var weapon = hierarchy.Spawn(At(0, 0, 1), turret);
    hierarchy.Run();

    var copy = world.Clone(turret);
    hierarchy.RunAndVerify();

    Assert.Equal([turret, copy], hierarchy.ChildrenOf(tank));
    Assert.Equal([weapon], hierarchy.ChildrenOf(turret));
    Assert.Equal(new Vector3(10, 1, 1), hierarchy.PositionOf(Assert.Single(hierarchy.ChildrenOf(copy))));
    Assert.Equal(5u, world.EntityCount);
  }

  [Fact]
  public void Many_copies_each_have_their_own_hierarchy() {
    using var hierarchy = new HierarchyWorld();
    var world = hierarchy.World;
    var tank = hierarchy.Spawn(At(1));
    hierarchy.Spawn(At(0, 0, 1), hierarchy.Spawn(At(0, 1), tank));
    hierarchy.Run();
    var position = 100;
    using (var scope = world.CloneMany(tank, 1000)) {
      foreach (var chunk in scope) {
        foreach (ref var local in chunk.Write<LocalTransform>()) local.Position.X = position++;
      }
    }

    hierarchy.RunAndVerify();

    Assert.Equal(3003u, world.EntityCount);
    var weapons = new List<float>();
    using var weaponScope = world.Query().Read<WorldTransform>().All<Parent>().None<Child>().Prepare().Read();
    foreach (var chunk in weaponScope) {
      foreach (ref readonly var transform in chunk.Read<WorldTransform>()) {
        Assert.Equal(new Vector3(transform.Value.M41, 1, 1), transform.Value.Translation);
        weapons.Add(transform.Value.M41);
      }
    }

    Assert.Equal([1f, .. Enumerable.Range(100, 1000).Select(static index => (float)index)], weapons.Order());
  }

  // Each row of the table in the guide.
  [Fact]
  public void A_child_attached_since_the_last_run_is_not_cloned() {
    using var hierarchy = new HierarchyWorld();
    var chain = hierarchy.SpawnChain(2, At(1));
    hierarchy.Run();
    hierarchy.Spawn(At(5), chain[0]);
    hierarchy.World.Add(hierarchy.Spawn(At(6)), new Parent { Value = chain[0] });

    var copy = hierarchy.World.Clone(chain[0]);
    hierarchy.RunAndVerify();

    Assert.Equal(3, hierarchy.ChildrenOf(chain[0]).Length);
    Assert.Single(hierarchy.ChildrenOf(copy));
    Assert.Equal(6u, hierarchy.World.EntityCount);
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void Without_a_run_the_root_is_cloned_alone(bool deferred) {
    using var hierarchy = new HierarchyWorld();
    using var commands = hierarchy.World.CreateCommandBuffer();
    var root = commands.Create();
    commands.Add(commands.Create(), new Parent { Value = commands.Reference(root) });
    Entity copy;
    if (deferred) {
      var recorded = commands.Clone(root);
      Assert.True(commands.Playback().Succeeded);
      copy = commands.Resolve(recorded);
    }
    else {
      Assert.True(commands.Playback().Succeeded);
      copy = hierarchy.World.Clone(commands.Resolve(root));
    }

    hierarchy.RunAndVerify();
    Assert.Equal(3u, hierarchy.World.EntityCount);
    Assert.Empty(hierarchy.ChildrenOf(copy));
  }

  [Fact]
  public void A_child_destroyed_since_the_last_run_is_not_cloned() {
    using var hierarchy = new HierarchyWorld();
    var chain = hierarchy.SpawnChain(3, At(1));
    var other = hierarchy.Spawn(At(7), chain[0]);
    hierarchy.Run();
    hierarchy.World.Destroy(chain[1]);

    var copy = hierarchy.World.Clone(chain[0]);

    // Not the one below it either, because nothing alive leads to it.
    Assert.Equal(5u, hierarchy.World.EntityCount);
    hierarchy.RunAndVerify();
    Assert.Equal([other], hierarchy.ChildrenOf(chain[0]));
    Assert.Single(hierarchy.ChildrenOf(copy));
    Assert.Equal(4u, hierarchy.World.EntityCount);
  }

  [Fact]
  public void A_child_detached_since_the_last_run_is_cloned_without_a_parent() {
    using var hierarchy = new HierarchyWorld();
    var chain = hierarchy.SpawnChain(2, At(1));
    hierarchy.Run();
    hierarchy.World.Remove<Parent>(chain[1]);

    var copy = hierarchy.World.Clone(chain[0]);
    hierarchy.RunAndVerify();

    Assert.Equal(4u, hierarchy.World.EntityCount);
    Assert.Empty(hierarchy.ChildrenOf(copy));
    Assert.DoesNotContain(hierarchy.Living(), hierarchy.Has<Parent>);
  }

  [Fact]
  public void A_child_moved_since_the_last_run_is_cloned_to_its_new_parent() {
    using var hierarchy = new HierarchyWorld();
    var chain = hierarchy.SpawnChain(2, At(1));
    var other = hierarchy.Spawn(At(50));
    hierarchy.Run();
    hierarchy.Set(chain[1], new Parent { Value = other });

    var copy = hierarchy.World.Clone(chain[0]);
    hierarchy.RunAndVerify();

    Assert.Equal(5u, hierarchy.World.EntityCount);
    Assert.Empty(hierarchy.ChildrenOf(copy));
    var children = hierarchy.ChildrenOf(other);
    Assert.Equal(2, children.Length);
    Assert.Contains(chain[1], children);
    Assert.All(children, child => Assert.Equal(new Vector3(51, 0, 0), hierarchy.PositionOf(child)));
  }

  [Theory]
  [InlineData(1)]
  [InlineData(2)]
  public void Random_hierarchies_are_cloned_whole(int seed) {
    using var hierarchy = new HierarchyWorld();
    var random = new Random(seed);
    var entities = new List<Entity>();
    for (var round = 0; round < 60; round++) {
      for (var index = 0; index < 5; index++) {
        var parent = entities.Count == 0 || random.Next(3) == 0 ? default : entities[random.Next(entities.Count)];
        entities.Add(hierarchy.Spawn(At(random.Next(9), random.Next(9)), parent));
      }

      hierarchy.Run();
      var source = entities[random.Next(entities.Count)];
      var before = hierarchy.World.EntityCount;
      var size = CountBelow(hierarchy, source);
      var copy = hierarchy.World.Clone(source);
      Assert.Equal(before + (uint)size, hierarchy.World.EntityCount);
      hierarchy.RunAndVerify();
      Assert.Equal(size, CountBelow(hierarchy, copy));
      hierarchy.World.Destroy(copy);
      hierarchy.RunAndVerify();
      Assert.Equal(before, hierarchy.World.EntityCount);
    }
  }

  private static int CountBelow(HierarchyWorld hierarchy, Entity entity)
    => 1 + hierarchy.ChildrenOf(entity).Sum(child => CountBelow(hierarchy, child));

  private static Entity Clone(World world, Entity source, bool recorded) {
    if (!recorded) {
      return world.Clone(source);
    }

    using var commands = world.CreateCommandBuffer();
    var copy = commands.Clone(source);
    Assert.True(commands.Playback().Succeeded);
    return commands.Resolve(copy);
  }
}

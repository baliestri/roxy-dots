// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Numerics;
using Roxy.Entities.Transforms.Tests.Fixtures;
using static Roxy.Entities.Transforms.Tests.Fixtures.HierarchyWorld;

namespace Roxy.Entities.Transforms.Tests;

public sealed class DestructionTests {
  [Theory]
  [InlineData(false, 0)]
  [InlineData(true, 0)]
  [InlineData(false, 1)]
  [InlineData(true, 1)]
  [InlineData(false, 3)]
  [InlineData(true, 3)]
  public void Destroying_an_entity_destroys_everything_below_it(bool recorded, int destroyed) {
    using var hierarchy = new HierarchyWorld();
    var chain = hierarchy.SpawnChain(4, At(1));
    hierarchy.Run();

    using (var changes = new HierarchyChanges(hierarchy.World, recorded)) {
      changes.Destroy(chain[destroyed]);
    }

    Assert.All(chain[(destroyed + 1)..], entity => Assert.True(hierarchy.World.Exists(entity)));
    hierarchy.RunAndVerify();

    Assert.All(chain[..destroyed], entity => Assert.True(hierarchy.World.Exists(entity)));
    Assert.All(chain[destroyed..], entity => Assert.False(hierarchy.World.Exists(entity)));
    Assert.Equal((uint)destroyed, hierarchy.World.EntityCount);
    Assert.Equal(0u, hierarchy.AwaitingCleanup);
  }

  [Theory]
  [InlineData(false, false)]
  [InlineData(true, false)]
  [InlineData(false, true)]
  [InlineData(true, true)]
  public void A_parent_and_its_child_can_be_destroyed_together(bool recorded, bool childFirst) {
    using var hierarchy = new HierarchyWorld();
    var chain = hierarchy.SpawnChain(4, At(1));
    var sibling = hierarchy.Spawn(At(5), chain[0]);
    hierarchy.Run();

    using (var changes = new HierarchyChanges(hierarchy.World, recorded)) {
      changes.Destroy(childFirst ? chain[2] : chain[1]);
      changes.Destroy(childFirst ? chain[1] : chain[2]);
    }

    hierarchy.RunAndVerify();

    Assert.Equal([sibling], hierarchy.ChildrenOf(chain[0]));
    Assert.Equal(2u, hierarchy.World.EntityCount);
    Assert.Equal(0u, hierarchy.AwaitingCleanup);
  }

  [Fact]
  public void A_chain_of_10000_is_destroyed_from_its_root() {
    using var hierarchy = new HierarchyWorld();
    var chain = hierarchy.SpawnChain(10_000, At(1));
    hierarchy.Run();

    hierarchy.World.Destroy(chain[0]);
    hierarchy.Run();

    Assert.Equal(0u, hierarchy.World.EntityCount);
    Assert.Equal(0u, hierarchy.AwaitingCleanup);
  }

  [Theory]
  [InlineData(1)]
  [InlineData(2)]
  [InlineData(3)]
  public void A_survivor_is_detached_and_stays_where_it_was_with_its_children(int survivor) {
    using var hierarchy = new HierarchyWorld();
    var local = At(1, 2, 3) with {
      Rotation = Quaternion.CreateFromAxisAngle(Vector3.Normalize(new Vector3(1, 2, 3)), 0.7f),
      Scale = new Vector3(1.5f)
    };
    var chain = hierarchy.SpawnChain(5, local);
    hierarchy.World.Add<SurvivesParent>(chain[survivor]);
    hierarchy.Run();
    var before = chain.Select(hierarchy.Get<WorldTransform>).ToArray();

    hierarchy.World.Destroy(chain[0]);
    hierarchy.RunAndVerify();

    Assert.Equal((uint)(5 - survivor), hierarchy.World.EntityCount);
    Assert.Equal(0u, hierarchy.AwaitingCleanup);
    Assert.False(hierarchy.Has<Parent>(chain[survivor]));
    for (var index = survivor; index < 5; index++) {
      var distance = Vector3.Distance(before[index].Value.Translation, hierarchy.PositionOf(chain[index]));
      Assert.True(distance < 1e-3f, $"Entity {index} moved by {distance}.");
    }
  }

  [Fact]
  public void A_survivor_that_was_never_computed_keeps_its_local_transform() {
    using var hierarchy = new HierarchyWorld();
    var parent = hierarchy.World.Create();
    var child = hierarchy.Spawn(At(7), parent);
    hierarchy.World.Add<SurvivesParent>(child);
    hierarchy.World.Destroy(parent);

    hierarchy.RunAndVerify();

    Assert.Equal(new Vector3(7, 0, 0), hierarchy.PositionOf(child));
    Assert.False(hierarchy.Has<Parent>(child));
  }

  [Fact]
  public void A_survivor_without_transforms_is_detached() {
    using var hierarchy = new HierarchyWorld();
    var parent = hierarchy.SpawnGroup();
    var survivor = hierarchy.SpawnGroup(parent);
    var child = hierarchy.Spawn(At(3), survivor);
    hierarchy.World.Add<SurvivesParent>(survivor);
    hierarchy.Run();

    hierarchy.World.Destroy(parent);
    hierarchy.RunAndVerify();

    Assert.Equal([child], hierarchy.ChildrenOf(survivor));
    Assert.Equal(2u, hierarchy.World.EntityCount);
  }

  [Fact]
  public void A_child_moved_before_the_run_is_not_an_orphan() {
    using var hierarchy = new HierarchyWorld();
    var first = hierarchy.Spawn(At(10));
    var second = hierarchy.Spawn(At(20));
    var moved = hierarchy.Spawn(At(1), first);
    var detached = hierarchy.Spawn(At(2), first);
    var left = hierarchy.Spawn(At(3), first);
    hierarchy.Run();

    hierarchy.World.Destroy(first);
    hierarchy.Set(moved, new Parent { Value = second });
    hierarchy.World.Remove<Parent>(detached);
    hierarchy.RunAndVerify();

    Assert.Equal([moved], hierarchy.ChildrenOf(second));
    Assert.Equal(new Vector3(2, 0, 0), hierarchy.PositionOf(detached));
    Assert.False(hierarchy.World.Exists(left));
    Assert.Equal(0u, hierarchy.AwaitingCleanup);
  }

  [Fact]
  public void An_entity_attached_to_one_that_the_run_destroys_goes_with_it() {
    using var hierarchy = new HierarchyWorld();
    var tank = hierarchy.Spawn(At(10));
    var turret = hierarchy.Spawn(At(1), tank);
    hierarchy.Run();

    hierarchy.World.Destroy(tank);
    // The turret is still alive here, and has no list yet.
    var weapon = hierarchy.Spawn(At(1), turret);
    var scope = hierarchy.Spawn(At(1), weapon);
    hierarchy.RunAndVerify();

    Assert.All([turret, weapon, scope], entity => Assert.False(hierarchy.World.Exists(entity)));
    Assert.Equal(0u, hierarchy.World.EntityCount);
    Assert.Equal(0u, hierarchy.AwaitingCleanup);
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void An_entity_attached_to_a_dead_parent_is_an_orphan(bool survives) {
    using var hierarchy = new HierarchyWorld();
    var parent = hierarchy.Spawn(At(10));
    hierarchy.Run();
    hierarchy.World.Destroy(parent);

    var child = hierarchy.Spawn(At(1), parent);
    if (survives) {
      hierarchy.World.Add<SurvivesParent>(child);
    }

    hierarchy.RunAndVerify();

    Assert.Equal(survives, hierarchy.World.Exists(child));
    Assert.Equal(0u, hierarchy.AwaitingCleanup);
  }

  [Fact]
  public void A_reused_slot_is_not_taken_for_the_parent_that_had_it() {
    using var hierarchy = new HierarchyWorld();
    var parents = Enumerable.Range(0, 8).Select(_ => hierarchy.Spawn(At(1))).ToArray();
    // Attached, but not seen by a run, so the parents have nothing that outlives them and their slots are free at once.
    var children = parents.Select(parent => hierarchy.Spawn(At(2), parent)).ToArray();
    foreach (var parent in parents) hierarchy.World.Destroy(parent);
    var strangers = parents.Select(_ => hierarchy.Spawn(At(100))).ToArray();
    Assert.Equal(parents.Select(static parent => parent.Index).Order(),
      strangers.Select(static stranger => stranger.Index).Order());
    var friend = hierarchy.Spawn(At(1), strangers[3]);

    hierarchy.RunAndVerify();

    Assert.All(children, child => Assert.False(hierarchy.World.Exists(child)));
    Assert.Equal(9u, hierarchy.World.EntityCount);
    Assert.Equal([friend], hierarchy.ChildrenOf(strangers[3]));
    Assert.False(hierarchy.Has<Child>(strangers[0]));
  }

  [Fact]
  public void Other_cleanup_components_keep_waiting() {
    using var hierarchy = new HierarchyWorld();
    var chain = hierarchy.SpawnChain(3, At(1));
    foreach (var entity in chain) hierarchy.World.Add(entity, new Socket { Handle = 5 });
    hierarchy.Run();

    hierarchy.World.Destroy(chain[0]);
    hierarchy.RunAndVerify();

    Assert.Equal(0u, hierarchy.World.EntityCount);
    Assert.Equal(3u, hierarchy.AwaitingCleanup);
    Assert.All(chain, entity =>
    {
      Assert.True(hierarchy.World.IsAwaitingCleanup(entity));
      Assert.Equal(5, hierarchy.Get<Socket>(entity).Handle);
      Assert.False(hierarchy.Has<Child>(entity));
      Assert.False(hierarchy.Has<AttachedTo>(entity));
    });

    // Nothing is left for the system to do with them.
    hierarchy.RunAndVerify();
    hierarchy.World.Remove<Socket>(hierarchy.World.Query().All<Socket>().Prepare());
    Assert.Equal(0u, hierarchy.AwaitingCleanup);
  }

  [Fact]
  public void Removing_Parent_first_keeps_every_child() {
    using var hierarchy = new HierarchyWorld();
    var parent = hierarchy.Spawn(At(10));
    var children = Enumerable.Range(0, 3).Select(index => hierarchy.Spawn(At(index), parent)).ToArray();
    hierarchy.Run();

    foreach (var child in hierarchy.ChildrenOf(parent)) hierarchy.World.Remove<Parent>(child);
    hierarchy.World.Destroy(parent);
    hierarchy.RunAndVerify();

    Assert.All(children, child => Assert.True(hierarchy.World.Exists(child)));
    Assert.Equal(3u, hierarchy.World.EntityCount);
  }

  [Fact]
  public void Every_living_parent_can_be_destroyed_with_a_query() {
    using var hierarchy = new HierarchyWorld();
    var socketed = hierarchy.SpawnChain(2, At(1));
    hierarchy.SpawnChain(3, At(1));
    hierarchy.Run();
    hierarchy.World.Destroy(socketed[0]);

    // The one destroyed above still has its list, so the query has to leave it out.
    Assert.Throws<InvalidOperationException>(() =>
      hierarchy.World.Destroy(hierarchy.World.Query().All<Child>().Prepare()));
    hierarchy.World.Destroy(hierarchy.World.Query().All<Child>().None<AwaitingCleanup>().Prepare());
    hierarchy.RunAndVerify();

    Assert.Equal(0u, hierarchy.World.EntityCount);
    Assert.Equal(0u, hierarchy.AwaitingCleanup);
  }
}

// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Numerics;
using Roxy.Entities.Transforms.Tests.Fixtures;
using static Roxy.Entities.Transforms.Tests.Fixtures.HierarchyWorld;

namespace Roxy.Entities.Transforms.Tests;

/// <summary>Attaching, moving to another parent, and detaching, from the World and from command buffers.</summary>
public sealed class AttachmentTests {
  private readonly static Comparer<Entity> _byIndex =
    Comparer<Entity>.Create(static (left, right) => left.Index.CompareTo(right.Index));

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void Attaching_makes_a_child_that_moves_with_its_parent(bool recorded) {
    using var hierarchy = new HierarchyWorld();
    var tank = hierarchy.Spawn(At(10));
    var turret = hierarchy.Spawn(At(0, 2));
    hierarchy.Run();

    using (var changes = new HierarchyChanges(hierarchy.World, recorded)) {
      changes.Attach(turret, tank);
    }

    hierarchy.RunAndVerify();

    Assert.Equal([turret], hierarchy.ChildrenOf(tank));
    Assert.Equal(new Vector3(10, 2, 0), hierarchy.PositionOf(turret));
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void Setting_the_parent_moves_a_child_and_leaves_its_siblings(bool recorded) {
    using var hierarchy = new HierarchyWorld();
    var first = hierarchy.Spawn(At(10));
    var second = hierarchy.Spawn(At(20));
    var children = Enumerable.Range(0, 5).Select(index => hierarchy.Spawn(At(0, index), first)).ToArray();
    hierarchy.Run();

    using (var changes = new HierarchyChanges(hierarchy.World, recorded)) {
      changes.Move(children[1], second);
      changes.Move(children[3], second);
    }

    hierarchy.RunAndVerify();

    Assert.Equal([children[0], children[2], children[4]], hierarchy.ChildrenOf(first).Order(_byIndex));
    Assert.Equal([children[1], children[3]], hierarchy.ChildrenOf(second).Order(_byIndex));
    Assert.Equal(new Vector3(20, 3, 0), hierarchy.PositionOf(children[3]));
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void Removing_the_parent_detaches(bool recorded) {
    using var hierarchy = new HierarchyWorld();
    var tank = hierarchy.Spawn(At(10));
    var turret = hierarchy.Spawn(At(0, 2), tank);
    hierarchy.Run();

    using (var changes = new HierarchyChanges(hierarchy.World, recorded)) {
      changes.Detach(turret);
    }

    hierarchy.RunAndVerify();

    Assert.False(hierarchy.Has<Child>(tank));
    Assert.False(hierarchy.Has<AttachedTo>(turret));
    Assert.Equal(new Vector3(0, 2, 0), hierarchy.PositionOf(turret));
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void A_default_parent_means_no_parent(bool wasAttached) {
    using var hierarchy = new HierarchyWorld();
    var tank = hierarchy.Spawn(At(10));
    var turret = hierarchy.Spawn(At(0, 2));
    hierarchy.World.Add(turret, new Parent { Value = wasAttached ? tank : default });
    if (wasAttached) {
      hierarchy.Run();
      hierarchy.Set(turret, default(Parent));
    }

    hierarchy.RunAndVerify();

    Assert.True(hierarchy.World.Exists(turret));
    Assert.False(hierarchy.Has<Parent>(turret));
    Assert.False(hierarchy.Has<Child>(tank));
    Assert.Equal(new Vector3(0, 2, 0), hierarchy.PositionOf(turret));
  }

  [Fact]
  public void Only_the_last_of_several_changes_before_a_run_counts() {
    using var hierarchy = new HierarchyWorld();
    var parents = Enumerable.Range(0, 3).Select(index => hierarchy.Spawn(At(index * 10))).ToArray();
    var child = hierarchy.Spawn(At(1), parents[0]);
    hierarchy.Run();

    hierarchy.Set(child, new Parent { Value = parents[1] });
    hierarchy.World.Remove<Parent>(child);
    hierarchy.World.Add(child, new Parent { Value = parents[2] });
    hierarchy.RunAndVerify();

    Assert.False(hierarchy.Has<Child>(parents[0]));
    Assert.False(hierarchy.Has<Child>(parents[1]));
    Assert.Equal([child], hierarchy.ChildrenOf(parents[2]));

    // Leaving and coming back is no change at all.
    hierarchy.World.Remove<Parent>(child);
    hierarchy.World.Add(child, new Parent { Value = parents[2] });
    hierarchy.RunAndVerify();
    Assert.Equal([child], hierarchy.ChildrenOf(parents[2]));
  }

  [Fact]
  public void Children_can_trade_places_with_their_parent() {
    using var hierarchy = new HierarchyWorld();
    var chain = hierarchy.SpawnChain(3, At(1));
    hierarchy.Run();

    hierarchy.World.Remove<Parent>(chain[1]);
    hierarchy.World.Add(chain[0], new Parent { Value = chain[2] });
    hierarchy.RunAndVerify();

    Assert.Equal([chain[2]], hierarchy.ChildrenOf(chain[1]));
    Assert.Equal([chain[0]], hierarchy.ChildrenOf(chain[2]));
    Assert.False(hierarchy.Has<Child>(chain[0]));
  }

  [Fact]
  public void Every_child_of_a_wide_parent_can_leave_at_once() {
    using var hierarchy = new HierarchyWorld();
    var first = hierarchy.Spawn(At(10));
    var second = hierarchy.Spawn(At(20));
    var children = Enumerable.Range(0, 5000).Select(index => hierarchy.Spawn(At(0, index), first)).ToArray();
    hierarchy.RunAndVerify();
    Assert.Equal(children.Length, hierarchy.ChildrenOf(first).Length);

    foreach (var child in children) hierarchy.Set(child, new Parent { Value = second });
    hierarchy.RunAndVerify();

    Assert.False(hierarchy.Has<Child>(first));
    Assert.Equal(children.Length, hierarchy.ChildrenOf(second).Length);
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void A_parent_of_another_World_is_refused_before_anything_changes(bool attached) {
    using var hierarchy = new HierarchyWorld();
    using var other = hierarchy.Runtime.CreateWorld();
    var tank = hierarchy.Spawn(At(10));
    var turret = hierarchy.Spawn(At(1), tank);
    var weapon = hierarchy.Spawn(At(1));
    hierarchy.Run();

    // Both name an entity of another World, as in a snapshot that was restored without mapping its handles.
    var foreign = other.Create();
    hierarchy.Set(turret, new Parent { Value = foreign });
    if (attached) {
      hierarchy.Set(turret, new AttachedTo { Value = foreign });
    }

    hierarchy.World.Add(weapon, new Parent { Value = tank });
    for (var attempt = 0; attempt < 2; attempt++) {
      var exception = Assert.Throws<InvalidOperationException>(hierarchy.Run);
      Assert.Contains("another World", exception.Message, StringComparison.Ordinal);
      Assert.Equal([turret], hierarchy.ChildrenOf(tank));
      Assert.False(hierarchy.Has<AttachedTo>(weapon));
    }

    hierarchy.Set(turret, new Parent { Value = tank });
    if (attached) {
      hierarchy.Set(turret, new AttachedTo { Value = tank });
    }

    hierarchy.RunAndVerify();
    Assert.Equal([turret, weapon], hierarchy.ChildrenOf(tank));
  }
}

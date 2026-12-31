// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Numerics;
using Roxy.Entities.Transforms.Tests.Fixtures;
using static Roxy.Entities.Transforms.Tests.Fixtures.HierarchyWorld;

namespace Roxy.Entities.Transforms.Tests;

public sealed class WorldTransformTests {
  [Fact]
  public void An_entity_without_a_parent_has_its_local_transform() {
    using var hierarchy = new HierarchyWorld();
    var local = At(1, 2, 3) with { Scale = new Vector3(2) };
    var entity = hierarchy.Spawn(local);

    hierarchy.RunAndVerify();

    AssertSameBits(local.ToMatrix(), hierarchy.Get<WorldTransform>(entity).Value);
  }

  [Theory]
  [InlineData(0)]
  [InlineData(5000)]
  [InlineData(9999)]
  public void A_chain_of_10000_moves_in_the_run_in_which_one_of_it_moved(int moved) {
    using var hierarchy = new HierarchyWorld();
    var chain = hierarchy.SpawnChain(10_000, At(1));
    hierarchy.RunAndVerify();
    Assert.Equal(10_000, hierarchy.PositionOf(chain[^1]).X);

    hierarchy.Set(chain[moved], At(1, 5));
    hierarchy.RunAndVerify();

    Assert.Equal(new Vector3(10_000, 5, 0), hierarchy.PositionOf(chain[^1]));
  }

  [Fact]
  public void Every_entity_of_a_chain_can_move_at_once() {
    using var hierarchy = new HierarchyWorld();
    var chain = hierarchy.SpawnChain(10_000, At(1));
    hierarchy.Run();

    foreach (var entity in chain) hierarchy.Set(entity, At(2));
    hierarchy.RunAndVerify();

    Assert.Equal(20_000, hierarchy.PositionOf(chain[^1]).X);
  }

  [Fact]
  public void A_wide_and_deep_tree_is_correct_whatever_moves() {
    using var hierarchy = new HierarchyWorld();
    var random = new Random(7);
    var entities = new List<Entity> { hierarchy.Spawn(Next(random)) };
    for (var index = 1; index < 2000; index++)
      // The recent ones are preferred, which makes the tree deep.
      entities.Add(hierarchy.Spawn(Next(random), entities[Math.Max(0, index - 1 - random.Next(40))]));
    hierarchy.RunAndVerify();

    for (var round = 0; round < 20; round++) {
      for (var change = 0; change < 1 << round / 2; change++)
        hierarchy.Set(entities[random.Next(entities.Count)], Next(random));
      hierarchy.RunAndVerify();
    }
  }

  [Fact]
  public void Shear_is_kept() {
    using var hierarchy = new HierarchyWorld();
    var parent = hierarchy.Spawn(LocalTransform.Identity with { Scale = new Vector3(4, 1, 1) });
    var turned = LocalTransform.Identity with {
      Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 4)
    };
    var child = hierarchy.Spawn(turned, parent);

    hierarchy.RunAndVerify();

    var world = hierarchy.Get<WorldTransform>(child).Value;
    var dot = world.M11 * world.M21 + world.M12 * world.M22 + world.M13 * world.M23;
    Assert.True(MathF.Abs(dot) > 1, "The axes of the child must no longer be perpendicular.");
  }

  [Fact]
  public void An_entity_without_both_transforms_passes_on_the_ones_of_its_parent() {
    using var hierarchy = new HierarchyWorld();
    var root = hierarchy.Spawn(At(10));
    var group = hierarchy.SpawnGroup(root);
    var half = hierarchy.SpawnGroup(group);
    hierarchy.World.Add(half, At(1000));
    var leaf = hierarchy.Spawn(At(1), half);
    var orphanGroup = hierarchy.SpawnGroup();
    var other = hierarchy.Spawn(At(3), orphanGroup);
    hierarchy.RunAndVerify();
    Assert.Equal(new Vector3(11, 0, 0), hierarchy.PositionOf(leaf));
    Assert.Equal(new Vector3(3, 0, 0), hierarchy.PositionOf(other));

    hierarchy.Set(root, At(20));
    hierarchy.RunAndVerify();
    Assert.Equal(new Vector3(21, 0, 0), hierarchy.PositionOf(leaf));

    // The group moves, and only what hangs from it has transforms.
    hierarchy.World.Add(orphanGroup, new Parent { Value = root });
    hierarchy.Set(group, new Parent { Value = orphanGroup });
    hierarchy.RunAndVerify();
    Assert.Equal(new Vector3(23, 0, 0), hierarchy.PositionOf(other));
  }

  [Theory]
  [InlineData(false, false)]
  [InlineData(true, false)]
  [InlineData(false, true)]
  [InlineData(true, true)]
  public void Taking_a_transform_away_and_giving_it_back_moves_what_is_below(bool root, bool takeWorld) {
    using var hierarchy = new HierarchyWorld();
    var chain = hierarchy.SpawnChain(5, At(1));
    var changed = chain[root ? 0 : 2];
    hierarchy.RunAndVerify();

    if (takeWorld) {
      hierarchy.World.Remove<WorldTransform>(changed);
    }
    else {
      hierarchy.World.Remove<LocalTransform>(changed);
    }

    hierarchy.RunAndVerify();
    Assert.Equal(4, hierarchy.PositionOf(chain[4]).X);

    if (takeWorld) {
      hierarchy.World.Add<WorldTransform>(changed);
    }
    else {
      hierarchy.World.Add(changed, At(1));
    }

    hierarchy.RunAndVerify();
    Assert.Equal(5, hierarchy.PositionOf(chain[4]).X);
  }

  [Fact]
  public void A_long_chain_without_transforms_is_followed_once() {
    using var hierarchy = new HierarchyWorld();
    var root = hierarchy.Spawn(At(1));
    var last = root;
    for (var index = 0; index < 10_000; index++) last = hierarchy.SpawnGroup(last);
    var leaves = Enumerable.Range(0, 1000).Select(index => hierarchy.Spawn(At(0, index), last)).ToArray();

    hierarchy.RunAndVerify();

    Assert.Equal(new Vector3(1, 999, 0), hierarchy.PositionOf(leaves[^1]));
  }

  [Fact]
  public void An_idle_run_writes_nothing() {
    using var hierarchy = new HierarchyWorld();
    hierarchy.Spawn(At(1));
    hierarchy.SpawnChain(5, At(1));
    hierarchy.Run();
    Assert.Equal(6, hierarchy.CountChangedWorlds());

    for (var run = 0; run < 3; run++) {
      hierarchy.Run();
      Assert.Equal(0, hierarchy.CountChangedWorlds());
    }
  }

  [Fact]
  public void A_transform_set_to_the_value_it_had_writes_nothing() {
    using var hierarchy = new HierarchyWorld();
    var flat = hierarchy.Spawn(At(1));
    var chain = hierarchy.SpawnChain(5, At(1));
    hierarchy.Run();
    hierarchy.CountChangedWorlds();

    hierarchy.Set(flat, At(1));
    foreach (var entity in chain) hierarchy.Set(entity, At(1));
    hierarchy.Set(chain[3], new Parent { Value = chain[2] });
    hierarchy.Run();

    Assert.Equal(0, hierarchy.CountChangedWorlds());
  }

  [Fact]
  public void A_hierarchy_that_shares_a_chunk_with_one_that_moved_is_not_written() {
    using var hierarchy = new HierarchyWorld();
    var moving = hierarchy.SpawnChain(3, At(1));
    var still = hierarchy.SpawnChain(3, At(2));
    // The roots share a chunk, and so do the middle ones. The last one of the still hierarchy has its own.
    hierarchy.World.Add<Apart>(still[2]);
    hierarchy.Run();
    hierarchy.CountChangedWorlds();

    hierarchy.Set(moving[0], At(5));
    hierarchy.RunAndVerify();

    // Two roots, two in the middle, and the last one of the hierarchy that moved.
    Assert.Equal(5, hierarchy.CountChangedWorlds());
  }

  [Fact]
  public void Moving_a_leaf_writes_only_the_leaf() {
    using var hierarchy = new HierarchyWorld();
    var chain = hierarchy.SpawnChain(4, At(1));
    hierarchy.Run();
    hierarchy.CountChangedWorlds();

    hierarchy.Set(chain[3], At(5));
    hierarchy.RunAndVerify();

    Assert.Equal(1, hierarchy.CountChangedWorlds());
  }

  private static LocalTransform Next(Random random)
    => new() {
      Position = new Vector3(random.NextSingle(), random.NextSingle(), random.NextSingle()),
      Rotation = Quaternion.Normalize(new Quaternion(random.NextSingle(), random.NextSingle(), random.NextSingle(), 1)),
      Scale = new Vector3(0.9f + random.NextSingle() / 5, 1, 1)
    };
}

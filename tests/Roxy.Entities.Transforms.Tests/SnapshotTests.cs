// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Buffers;
using System.Text;
using Roxy.Entities.Serialization;
using Roxy.Entities.Transforms.Tests.Fixtures;
using static Roxy.Entities.Transforms.Tests.Fixtures.HierarchyWorld;

namespace Roxy.Entities.Transforms.Tests;

public sealed class SnapshotTests {
  [Fact]
  public void The_names_in_a_snapshot_are_the_full_names_of_the_types() {
    using var source = new HierarchyWorld();
    source.SpawnChain(2, At(1));
    source.World.Add<SurvivesParent>(source.Living()[1]);
    source.Run();
    var writer = new ArrayBufferWriter<byte>();
    WorldSnapshot.Write(source.World, writer);

    // Renaming one of them would make the snapshots of applications unreadable.
    Assert.All(["Parent", "Child", "AttachedTo", "SurvivesParent", "LocalTransform", "WorldTransform"],
      name => Assert.True(
        writer.WrittenSpan.IndexOf(Encoding.UTF8.GetBytes($"Roxy.Entities.Transforms.{name}")) >= 0, name));
  }

  [Fact]
  public void The_first_run_after_restoring_has_nothing_to_compute() {
    using var source = new HierarchyWorld();
    source.Spawn(At(1));
    source.SpawnChain(5, At(1, 2, 3));
    source.Run();

    using var target = new HierarchyWorld();
    Restore(source.World, target.World);
    Assert.Equal(6, target.CountChangedWorlds());
    target.RunAndVerify();

    Assert.Equal(6u, target.World.EntityCount);
    Assert.Equal(0, target.CountChangedWorlds());
  }

  [Fact]
  public void A_snapshot_between_a_change_and_the_system_is_finished_after_restoring() {
    using var source = new HierarchyWorld();
    var chain = source.SpawnChain(4, At(1));
    var other = source.Spawn(At(100));
    var moved = source.Spawn(At(1), chain[0]);
    source.Run();
    // One destroyed parent, one child moved to another, one new child, and one attached to an entity that is gone.
    source.World.Destroy(chain[1]);
    source.Set(moved, new Parent { Value = other });
    var fresh = source.Spawn(At(7), chain[0]);
    var gone = source.World.Create();
    var orphan = source.Spawn(At(1), gone);
    source.World.Destroy(gone);

    using var target = new HierarchyWorld();
    Restore(source.World, target.World);
    Assert.Equal(1u, target.AwaitingCleanup);
    target.RunAndVerify();
    source.RunAndVerify();

    Assert.Equal(4u, source.World.EntityCount);
    Assert.Equal(4u, target.World.EntityCount);
    Assert.Equal(0u, target.AwaitingCleanup);
    var living = target.Living().Select(static entity => entity.Index).Order().ToArray();
    Assert.Equal(new[] { chain[0], other, moved, fresh }.Select(static entity => entity.Index).Order(), living);
    Assert.DoesNotContain(orphan.Index, living);
  }

  [Fact]
  public void Handles_that_were_not_mapped_are_refused_and_destroy_nothing() {
    using var source = new HierarchyWorld();
    source.SpawnChain(3, At(1));
    source.Run();

    using var target = new HierarchyWorld();
    Restore(source.World, target.World, new SnapshotOptions { MapEntityReferences = false });

    Assert.Throws<InvalidOperationException>(target.Run);
    Assert.Equal(3u, target.World.EntityCount);
  }

  private static void Restore(World source, World target, SnapshotOptions? options = null) {
    var writer = new ArrayBufferWriter<byte>();
    WorldSnapshot.Write(source, writer);
    WorldSnapshot.Read(target, writer.WrittenSpan, options);
  }
}

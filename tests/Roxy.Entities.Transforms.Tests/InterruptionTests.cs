// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Transforms.Tests.Fixtures;
using static Roxy.Entities.Transforms.Tests.Fixtures.HierarchyWorld;

namespace Roxy.Entities.Transforms.Tests;

/// <summary>Runs that could not start or finish, and what the next one makes of them.</summary>
public sealed class InterruptionTests {
  [Fact]
  public void A_component_that_is_not_registered_is_reported_when_preparing() {
    using var world = new RuntimeBuilder().Build().CreateWorld();

    Assert.Throws<InvalidOperationException>(() => TransformSystem.Prepare(world));
    Assert.Throws<ArgumentNullException>(static () => TransformSystem.Prepare(null!));
  }

  [Fact]
  public void A_run_during_an_access_fails_and_can_be_repeated() {
    using var hierarchy = new HierarchyWorld();
    var chain = hierarchy.SpawnChain(3, At(1));
    hierarchy.Run();
    hierarchy.Set(chain[0], At(5));
    hierarchy.Spawn(At(1), chain[1]);

    using (hierarchy.World.Read()) {
      Assert.Throws<InvalidOperationException>(hierarchy.Run);
    }

    hierarchy.RunAndVerify();

    Assert.Equal(7, hierarchy.PositionOf(chain[2]).X);
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void A_run_that_ran_out_of_memory_is_finished_by_the_next(bool undone) {
    var failures = 0;
    while (true) {
      var allocator = new FailingAllocator();
      using var hierarchy = new HierarchyWorld(allocator: allocator);
      var survivor = Prepare(hierarchy, out var attached);
      allocator.FailAfter(failures);
      if (Record.Exception(hierarchy.Run) is null) {
        Assert.False(allocator.HasFailed);
        break;
      }

      failures++;
      Assert.True(allocator.HasFailed);
      if (undone) {
        // What the interrupted run was attaching is detached again, so nothing may be left of it.
        foreach (var entity in attached.Where(hierarchy.Has<Parent>)) hierarchy.World.Remove<Parent>(entity);
      }

      hierarchy.RunAndVerify();
      Assert.Equal(0u, hierarchy.AwaitingCleanup);
      Assert.Equal(63u, hierarchy.World.EntityCount);
      Assert.Equal(3, hierarchy.PositionOf(survivor).X);
    }

    Assert.True(failures > 3, $"Only {failures} allocations were made to fail.");
  }

  // Everything a run can do at once: attach, with a list that outgrows its chunk, move, detach, destroy, and survive.
  private static Entity Prepare(HierarchyWorld hierarchy, out Entity[] attached) {
    var destroyed = hierarchy.SpawnChain(5, At(1));
    var survivor = destroyed[2];
    hierarchy.World.Add<SurvivesParent>(survivor);
    var kept = hierarchy.SpawnChain(5, At(1));
    var other = hierarchy.Spawn(At(1));
    hierarchy.Run();

    hierarchy.World.Destroy(destroyed[0]);
    hierarchy.Set(kept[4], new Parent { Value = other });
    hierarchy.World.Remove<Parent>(kept[2]);
    attached = Enumerable.Range(0, 54).Select(index => hierarchy.Spawn(At(index), index < 50 ? kept[4] : destroyed[4]))
      .ToArray();
    return survivor;
  }
}

// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Transforms.Tests.Fixtures;
using static Roxy.Entities.Transforms.Tests.Fixtures.HierarchyWorld;

namespace Roxy.Entities.Transforms.Tests;

public sealed class CycleTests {
  [Theory]
  [InlineData(1, false)]
  [InlineData(2, false)]
  [InlineData(1000, false)]
  [InlineData(1, true)]
  [InlineData(2, true)]
  [InlineData(1000, true)]
  public void A_cycle_is_reported_until_it_is_gone(int length, bool wasAttached) {
    using var hierarchy = new HierarchyWorld();
    var chain = hierarchy.SpawnChain(length, At(1));
    var bystander = hierarchy.Spawn(At(1));
    if (wasAttached) {
      hierarchy.Run();
    }

    hierarchy.World.Add(chain[0], new Parent { Value = chain[^1] });
    hierarchy.World.Add(bystander, new Parent { Value = chain[0] });
    var version = hierarchy.CountChangedWorlds();
    Assert.NotEqual(-1, version);
    for (var attempt = 0; attempt < 3; attempt++) {
      var exception = Assert.Throws<HierarchyCycleException>(hierarchy.Run);

      Assert.Equal(length + 1, exception.Entities.Count);
      Assert.Equal(exception.Entities[0], exception.Entities[^1]);
      Assert.Equal(length, exception.Entities.Distinct().Count());
      for (var index = 0; index < length; index++)
        Assert.Equal(exception.Entities[index + 1], hierarchy.Get<Parent>(exception.Entities[index]).Value);

      // Nothing was changed.
      Assert.False(hierarchy.Has<AttachedTo>(chain[0]));
      Assert.False(hierarchy.Has<AttachedTo>(bystander));
      Assert.Equal(0, hierarchy.CountChangedWorlds());
    }

    hierarchy.World.Remove<Parent>(chain[0]);
    hierarchy.RunAndVerify();
    Assert.True(hierarchy.Has<AttachedTo>(bystander));
  }

  [Fact]
  public void A_branch_that_leads_into_a_cycle_is_not_part_of_it() {
    using var hierarchy = new HierarchyWorld();
    var chain = hierarchy.SpawnChain(3, At(1));
    var branch = hierarchy.Spawn(At(1), chain[2]);
    hierarchy.Spawn(At(1), branch);
    hierarchy.World.Add(chain[0], new Parent { Value = chain[1] });

    var exception = Assert.Throws<HierarchyCycleException>(hierarchy.Run);

    Assert.Equal([chain[0], chain[1]], exception.Entities.Distinct().OrderBy(static entity => entity.Index));
  }

  [Fact]
  public void Destroying_an_entity_of_a_cycle_breaks_it() {
    using var hierarchy = new HierarchyWorld();
    var chain = hierarchy.SpawnChain(3, At(1));
    hierarchy.Run();
    hierarchy.World.Add(chain[0], new Parent { Value = chain[2] });
    Assert.Throws<HierarchyCycleException>(hierarchy.Run);

    hierarchy.World.Destroy(chain[1]);
    hierarchy.RunAndVerify();

    // The third hung from the second, and the first from the third.
    Assert.Equal(0u, hierarchy.World.EntityCount);
    Assert.Equal(0u, hierarchy.AwaitingCleanup);
  }

  [Fact]
  public void A_change_that_a_failed_run_saw_is_not_missed_by_the_next() {
    using var hierarchy = new HierarchyWorld();
    var parent = hierarchy.Spawn(At(10));
    var child = hierarchy.Spawn(At(1));
    var own = hierarchy.Spawn(At(1));
    hierarchy.World.Add<Apart>(own);
    hierarchy.Run();
    hierarchy.World.Add(child, new Parent { Value = parent });
    hierarchy.World.Add(own, new Parent { Value = own });
    Assert.Throws<HierarchyCycleException>(hierarchy.Run);

    // Touches only the chunk of the other entity.
    hierarchy.Set(own, default(Parent));
    hierarchy.RunAndVerify();

    Assert.Equal([child], hierarchy.ChildrenOf(parent));
  }

  [Fact]
  public void A_schedule_stops_and_can_run_again() {
    using var hierarchy = new HierarchyWorld();
    using var schedule = hierarchy.World.Schedule()
      .Group("Transforms", static group => group.Add<TransformSystem>())
      .Build();
    var entity = hierarchy.Spawn(At(1));
    hierarchy.World.Add(entity, new Parent { Value = entity });

    Assert.Throws<HierarchyCycleException>(schedule.Run);
    hierarchy.World.Remove<Parent>(entity);
    schedule.Run();

    hierarchy.Verify();
  }
}

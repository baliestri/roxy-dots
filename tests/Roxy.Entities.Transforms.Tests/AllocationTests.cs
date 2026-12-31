// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Transforms.Tests.Fixtures;
using static Roxy.Entities.Transforms.Tests.Fixtures.HierarchyWorld;

namespace Roxy.Entities.Transforms.Tests;

public sealed class AllocationTests {
  private const int ROUNDS = 4;

  [Fact]
  public void An_idle_run_allocates_nothing()
    => Measure(static (_, _, _) => { });

  [Fact]
  public void Moving_allocates_nothing()
    => Measure(static (hierarchy, entities, round) =>
    {
      using var write = hierarchy.World.Write();
      foreach (var entity in entities) write.Set(entity, At(round));
    });

  [Fact]
  public void Attaching_and_detaching_allocates_nothing()
    // The other entities stay in every archetype that these leave. A chunk that empties is freed, and creating it again
    // takes managed memory, whoever does it.
    => Measure(static (hierarchy, entities, _) =>
    {
      for (var index = 50; index < 2000; index += 100)
        if (hierarchy.Has<Parent>(entities[index])) {
          hierarchy.World.Remove<Parent>(entities[index]);
        }
        else {
          hierarchy.World.Add(entities[index], new Parent { Value = entities[index - 1] });
        }
    });

  [Theory]
  [InlineData(1)]
  [InlineData(40)]
  public void Destroying_allocates_what_the_World_takes_for_the_chunks_of_what_awaits_cleanup(int chains) {
    var system = DestroyChains(chains, static (hierarchy, _) => hierarchy.Run());

    // Nothing stays in the archetypes of what awaits cleanup, so each run that destroys creates their chunks again. The
    // same changes without the system take the same.
    var bare = DestroyChains(chains, static (hierarchy, orphans) =>
    {
      foreach (var orphan in orphans) hierarchy.World.Destroy(orphan);
      hierarchy.World.Remove<AttachedTo>(hierarchy.Waiting);
      hierarchy.World.Remove<Child>(hierarchy.WaitingParents);
    });

    Assert.Equal(bare, system);
  }

  private static long DestroyChains(int chains, Action<HierarchyWorld, Entity[]> clean) {
    using var hierarchy = new HierarchyWorld();
    hierarchy.SpawnChain(4, At(1));
    var roots = new Entity[chains];
    var orphans = new Entity[chains * 3];
    var allocated = 0L;
    for (var round = 0; round < 2 * ROUNDS; round++) {
      for (var chain = 0; chain < chains; chain++) {
        var entities = hierarchy.SpawnChain(4, At(1));
        roots[chain] = entities[0];
        entities.AsSpan(1).CopyTo(orphans.AsSpan(chain * 3));
      }

      hierarchy.Run();
      foreach (var root in roots) hierarchy.World.Destroy(root);
      var before = AllocationMeasurement.Start();
      clean(hierarchy, orphans);
      allocated = GC.GetAllocatedBytesForCurrentThread() - before;
      hierarchy.RunAndVerify();
      Assert.Equal(4u, hierarchy.World.EntityCount);
      Assert.Equal(0u, hierarchy.AwaitingCleanup);
    }

    return allocated;
  }

  // The first rounds warm the World and the runner up. The last ones do the same again.
  private static void Measure(Action<HierarchyWorld, Entity[], int> change) {
    using var hierarchy = new HierarchyWorld();
    var entities = new Entity[3000];
    for (var index = 0; index < entities.Length; index++)
      entities[index] = hierarchy.Spawn(At(1), index % 100 == 0 ? default : entities[index - 1]);
    hierarchy.RunAndVerify();
    for (var round = 0; round < ROUNDS; round++) {
      change(hierarchy, entities, round);
      hierarchy.Run();
    }

    for (var round = 0; round < ROUNDS; round++) {
      change(hierarchy, entities, round);
      var before = AllocationMeasurement.Start();
      hierarchy.Run();
      var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

      Assert.Equal(0, allocated);
    }

    hierarchy.Verify();
  }
}

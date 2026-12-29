// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Tests.Fixtures;
using static Roxy.Entities.Tests.Fixtures.CleanupComponents;

namespace Roxy.Entities.Tests.Cleanup;

public sealed class CleanupAllocationTests {
  private const int ENTITIES = 200;

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void Destroying_and_cleaning_up_allocates_no_managed_memory(bool recorded) {
    using var world = CreateCleanupRuntime().CreateWorld();
    using var commands = world.CreateCommandBuffer();
    var blueprint = world.Blueprint().Add(new Health(3)).Add(new Body(7)).Add<Voice>().Prepare();
    var entities = new Entity[ENTITIES];
    // One entity stays in each archetype: a chunk that empties is freed, and creating it again takes managed memory.
    Entity[] kept = [blueprint.Create(), blueprint.Create(), blueprint.Create()];
    world.Destroy(kept[1]);
    world.Destroy(kept[2]);
    world.Remove<Voice>(kept[2]);
    for (var iteration = 0; iteration < 8; iteration++) Cycle(world, recorded ? commands : null, blueprint, entities);

    var before = AllocationMeasurement.Start();
    for (var iteration = 0; iteration < 8; iteration++) Cycle(world, recorded ? commands : null, blueprint, entities);
    var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

    Assert.Equal(0L, allocated);
    Assert.Equal(1u, world.EntityCount);
    Assert.Equal(2u, world.GetStatistics().AwaitingCleanupCount);
  }

  private static void Cycle(World world, CommandBuffer? commands, EntityBlueprint blueprint, Entity[] entities) {
    for (var index = 0; index < entities.Length; index++) entities[index] = blueprint.Create();
    if (commands is null) {
      foreach (var entity in entities) world.Destroy(entity);
      foreach (var entity in entities) {
        world.Remove<Voice>(entity);
        world.Remove<Body>(entity);
      }

      return;
    }

    commands.Reset();
    foreach (var entity in entities) {
      commands.Destroy(entity);
      commands.Remove<Voice>(entity);
      commands.Remove<Body>(entity);
    }

    commands.Playback();
  }
}

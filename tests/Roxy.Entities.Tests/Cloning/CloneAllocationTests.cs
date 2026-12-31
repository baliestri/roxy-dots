// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Tests.Fixtures;
using static Roxy.Entities.Tests.Fixtures.CleanupComponents;
using static Roxy.Entities.Tests.Fixtures.CloneComponents;
using static Roxy.Entities.Tests.Fixtures.ReferenceComponents;
using static Roxy.Entities.Tests.Fixtures.TestBuffers;

namespace Roxy.Entities.Tests.Cloning;

public sealed class CloneAllocationTests {
  private const int GROUPS = 40;

  [Theory]
  [InlineData(1)]
  [InlineData(GROUPS)]
  public void Cloning_allocates_no_managed_memory_after_warmup(int count) {
    using var fixture = CreateGroup(out var tank);
    var world = fixture.World;
    var copies = world.Query().None<Body>().Prepare();
    Run(8);

    var before = AllocationMeasurement.Start();
    Run(8);
    var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

    Assert.Equal(0L, allocated);
    Assert.Equal(6u, world.EntityCount);
    return;

    void Run(int iterations) {
      for (var iteration = 0; iteration < iterations; iteration++) {
        for (var clone = 0; clone < GROUPS / count; clone++)
          if (count == 1) {
            world.Clone(tank);
          }
          else {
            using var scope = world.CloneMany(tank, count);
          }

        Trim(world, copies);
      }
    }
  }

  [Fact]
  public void Recording_and_playing_back_clones_allocates_no_managed_memory_after_warmup() {
    using var fixture = CreateGroup(out var tank);
    var world = fixture.World;
    var copies = world.Query().None<Body>().Prepare();
    using var commands = world.CreateCommandBuffer();
    for (var iteration = 0; iteration < 8; iteration++) Run();

    var before = AllocationMeasurement.Start();
    for (var iteration = 0; iteration < 8; iteration++) Run();
    var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

    Assert.Equal(0L, allocated);
    Assert.Equal(6u, world.EntityCount);
    return;

    void Run() {
      commands.Reset();
      for (var clone = 0; clone < GROUPS; clone++) {
        var copy = commands.Clone(tank);
        commands.Set(copy, new Health(clone));
        commands.Clone(copy);
      }

      if (!commands.Playback().Succeeded) {
        throw new InvalidOperationException("Playback failed.");
      }

      Trim(world, copies);
    }
  }

  // One copy stays in each archetype: a chunk that empties is freed, and creating it again takes managed memory.
  private static CloneWorld CreateGroup(out Entity tank) {
    var fixture = new CloneWorld();
    var world = fixture.World;
    var turret = fixture.Create(static (target, entity) => target.Add(entity, new Body(2)),
      static (target, entity) => target.AddBuffer(entity, Items(9)));
    var wheel = fixture.Create(static (target, entity) => target.Add(entity, new Body(3)));
    tank = fixture.Create(static (target, entity) => target.Add(entity, new Body(1)),
      static (target, entity) => target.Add(entity, new Health(1)));
    world.Add(tank, new Tank(turret, 1));
    world.Add(wheel, new Pair(tank, 1, wheel));
    world.AddBuffer(tank, [new Wheel(wheel)]);
    world.Clone(tank);
    return fixture;
  }

  // Destroys every copy but the first of each chunk.
  private static void Trim(World world, PreparedQuery copies) {
    Span<Entity> extra = stackalloc Entity[3 * 2 * GROUPS];
    var count = 0;
    using (var scope = copies.Read()) {
      foreach (var chunk in scope) {
        var rows = chunk.Entities[1..];
        rows.CopyTo(extra[count..]);
        count += rows.Length;
      }
    }

    foreach (var entity in extra[..count]) world.Destroy(entity);
  }
}

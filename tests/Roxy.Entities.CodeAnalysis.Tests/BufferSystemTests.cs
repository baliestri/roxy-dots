// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.CodeAnalysis.Tests.Fixtures;
using Roxy.Entities.CodeAnalysis.Tests.Harness;
using static Roxy.Entities.CodeAnalysis.Tests.Fixtures.BufferSystems;

namespace Roxy.Entities.CodeAnalysis.Tests;

/// <summary>Runs generated systems that take buffers. The fixtures give a buffer room for two waypoints.</summary>
public sealed class BufferSystemTests {
  private const int MANY = 6000;

  [Fact]
  public void A_system_changes_the_buffer_of_each_entity_that_has_one() {
    using var world = CreateWorld(null);
    var entities = CreatePaths(world, 40);
    var without = world.Create();
    world.Add(without, new Health(5));

    RefillSystem.Prepare(world).Run(default);

    AssertRefilled(world, entities);
    using var read = world.Read();
    Assert.False(read.Has<Waypoint>(without));
  }

  [Theory]
  [InlineData(3)]
  [InlineData(0)]
  [InlineData(-1)]
  public void A_parallel_system_grows_the_buffers_of_its_rows(int workers) {
    using var pool = workers < 0 ? null : new WorkerPool(workers);
    using var world = CreateWorld(pool);
    var entities = CreatePaths(world, MANY);

    RefillParallelSystem.Prepare(world).Run(default);

    AssertRefilled(world, entities);
    // Lengths go from zero to six, and only two fit in the chunk.
    Assert.Equal(entities.Where(static (_, index) => index % 7 > 2).Count(),
      world.GetStatistics().BufferBlockCount);
  }

  [Theory]
  [InlineData(3)]
  [InlineData(0)]
  [InlineData(-1)]
  public void Systems_read_the_buffers_of_other_entities(int workers) {
    using var pool = workers < 0 ? null : new WorkerPool(workers);
    using var world = CreateWorld(pool);
    var paths = CreatePaths(world, 7);
    RefillSystem.Prepare(world).Run(default);
    var gone = world.Create();
    world.Destroy(gone);
    var leader = CreateLeader(world, 0, [paths[3], paths[6], gone, paths[3]]);
    var lonely = CreateLeader(world, 0, []);

    GatherSystem.Prepare(world).Run(default);
    Assert.Equal((12, 0), (HealthOf(world, leader), HealthOf(world, lonely)));

    GatherParallelSystem.Prepare(world).Run(default);
    Assert.Equal((24, 0), (HealthOf(world, leader), HealthOf(world, lonely)));
  }

  [Fact]
  public void A_system_writes_the_buffers_of_other_entities() {
    using var world = CreateWorld(null);
    var paths = CreatePaths(world, 2);
    CreateLeader(world, 10, [paths[0], paths[1], paths[0]]);
    CreateLeader(world, 20, [paths[0]]);

    SendSystem.Prepare(world).Run(default);

    using var read = world.Read();
    Assert.Equal([new Waypoint(10), new Waypoint(10), new Waypoint(20)],
      read.GetBuffer<Waypoint>(paths[0]).AsReadOnlySpan());
    Assert.Equal([new Waypoint(10)], read.GetBuffer<Waypoint>(paths[1]).AsReadOnlySpan());
  }

  [Theory]
  [InlineData(3)]
  [InlineData(0)]
  public void A_concurrent_group_keeps_a_reader_after_the_writer_of_the_same_buffers(int workers) {
    using var pool = new WorkerPool(workers);
    using var world = CreateWorld(pool);
    var paths = CreatePaths(world, MANY);
    var leader = CreateLeader(world, 0, paths);
    using var schedule = world.Schedule()
      .Group("Simulation", static group => group.RunConcurrently()
        .Add<RefillParallelSystem>().Add<GatherParallelSystem>())
      .Build();

    schedule.Run();

    Assert.Equal(Enumerable.Range(0, MANY).Sum(static index => index % 7), HealthOf(world, leader));
  }

  [Fact]
  public void A_filtered_system_sees_what_was_written_through_a_buffer_or_a_lookup() {
    using var world = CreateWorld(null);
    world.SetResource(new ResourceSystems.Tally());
    var paths = CreatePaths(world, 5);
    CreateLeader(world, 1, [paths[0]]);
    var watch = WatchSystem.Prepare(world);
    watch.Run(default);
    Assert.Equal(5, Rows(world));

    // Nothing was written since.
    watch.Run(default);
    Assert.Equal(5, Rows(world));

    // The leader also has health, but no buffer that is watched.
    RefillSystem.Prepare(world).Run(default);
    watch.Run(default);
    Assert.Equal(10, Rows(world));

    SendSystem.Prepare(world).Run(default);
    watch.Run(default);
    Assert.Equal(15, Rows(world));
  }

  [Fact]
  public void A_system_skips_the_rows_its_filter_leaves_out() {
    using var world = CreateWorld(null);
    var entities = CreatePaths(world, 10);
    foreach (var entity in entities) world.Add<Visible>(entity);
    RefillSystem.Prepare(world).Run(default);
    using (var write = world.Write()) {
      for (var index = 0; index < entities.Length; index += 2) write.SetEnabled<Visible>(entities[index], false);
    }

    DropSystem.Prepare(world).Run(default);

    using var read = world.Read();
    for (var index = 0; index < entities.Length; index++)
      Assert.Equal(index % 2 == 0 ? index % 7 : 0, read.GetBuffer<Waypoint>(entities[index]).Length);
  }

  [Fact]
  public void Warm_runners_allocate_no_managed_memory_when_buffers_grow() {
    using var world = CreateWorld(null);
    foreach (var entity in CreatePaths(world, 1025)) world.Add<Visible>(entity);
    var refill = RefillSystem.Prepare(world);
    var drop = DropSystem.Prepare(world);
    for (var iteration = 0; iteration < 64; iteration++) Cycle();
    Assert.Equal(0, world.GetStatistics().BufferBlockCount);

    var before = AllocationMeasurement.Start();
    for (var iteration = 0; iteration < 64; iteration++) Cycle();
    var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

    Assert.Equal(0L, allocated);
    return;

    void Cycle() {
      refill.Run(default);
      drop.Run(default);
    }
  }

  private static World CreateWorld(WorkerPool? pool) {
    var builder = new RuntimeBuilder().AddModule<TestModule>();
    return (pool is null ? builder : builder.UseWorkers(pool)).Build().CreateWorld();
  }

  // Entities with an empty buffer, whose health is the length it will have.
  private static Entity[] CreatePaths(World world, int count) {
    var entities = new Entity[count];
    for (var index = 0; index < count; index++) {
      entities[index] = world.Create();
      world.Add(entities[index], new Health(index % 7));
      world.Add<Waypoint>(entities[index]);
    }

    return entities;
  }

  private static Entity CreateLeader(World world, int health, Entity[] followers) {
    var leader = world.Create();
    world.Add(leader, new Health(health));
    world.AddBuffer(leader, [.. followers.Select(static follower => new Follower(follower))]);
    return leader;
  }

  private static void AssertRefilled(World world, Entity[] entities) {
    using var read = world.Read();
    for (var index = 0; index < entities.Length; index++)
      Assert.Equal(Enumerable.Range(0, index % 7).Select(static value => new Waypoint(value)),
        read.GetBuffer<Waypoint>(entities[index]).AsReadOnlySpan().ToArray());
  }

  private static int HealthOf(World world, Entity entity) {
    using var read = world.Read();
    return read.Get<Health>(entity).Value;
  }

  private static int Rows(World world) {
    using var read = world.Read();
    return (int)read.Resource<ResourceSystems.Tally>().Rows;
  }
}

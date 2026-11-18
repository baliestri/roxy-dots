// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Numerics;
using Roxy.Entities.CodeAnalysis.Tests.Fixtures;
using Roxy.Entities.CodeAnalysis.Tests.Harness;
using static Roxy.Entities.CodeAnalysis.Tests.Fixtures.ResourceSystems;

namespace Roxy.Entities.CodeAnalysis.Tests;

/// <summary>Exercises generated runners of systems that take World resources.</summary>
public sealed class ResourceRunnerTests {
  private const int MANY = 1025;

  [Fact]
  public void Read_resource_is_looked_up_on_every_run_and_takes_no_run_argument() {
    using var world = CreateWorld();
    var entity = world.Create();
    world.Add(entity, new Velocity(Vector3.Zero));
    // Preparing does not need the resource; only running does.
    var runner = FallSystem.Prepare(world);
    world.SetResource(new Gravity { Y = -2 });
    runner.Run(default);
    world.SetResource(new Gravity { Y = -3 });
    runner.Run(default);
    using var read = world.Read();
    Assert.Equal(-5, read.Get<Velocity>(entity).Value.Y);
  }

  [Fact]
  public void Written_resource_is_the_one_in_the_World_and_is_shared_by_every_row() {
    using var world = CreateWorld();
    for (var index = 0; index < MANY; index++) world.Add(world.Create(), new Health(2));
    world.SetResource(new Tally { Rows = 10 });
    TallyHealthSystem.Prepare(world).Run(default);
    using var read = world.Read();
    Assert.Equal(new Tally { Rows = 10 + MANY, Sum = 2L * MANY }, read.Resource<Tally>());
  }

  [Fact]
  public void Written_resource_takes_write_access_even_when_every_column_is_read_only() {
    using var world = CreateWorld();
    world.Add(world.Create(), new Health(1));
    world.SetResource(new Tally());
    var runner = TallyHealthSystem.Prepare(world);
    using (world.Read()) {
      Assert.Throws<InvalidOperationException>(() => runner.Run(default));
    }

    runner.Run(default);
    using var read = world.Read();
    Assert.Equal(1, read.Resource<Tally>().Rows);
  }

  [Fact]
  public void Read_resource_does_not_change_the_access_the_columns_ask_for() {
    using var world = CreateWorld();
    world.Add(world.Create(), new Velocity(Vector3.Zero));
    world.SetResource(new Gravity { Y = 1 });
    var runner = FallSystem.Prepare(world);
    // FallSystem writes a column, so it conflicts with a reader as any writing runner does.
    using (world.Read()) {
      Assert.Throws<InvalidOperationException>(() => runner.Run(default));
    }

    runner.Run(default);
  }

  [Fact]
  public void Missing_resource_fails_before_any_row_runs_and_releases_access() {
    using var world = CreateWorld();
    var entity = world.Create();
    world.Add(entity, new Velocity(Vector3.One));
    var runner = FallSystem.Prepare(world);
    Assert.Throws<InvalidOperationException>(() => runner.Run(default));
    // Access was released: a structural change and a new scope both succeed.
    world.Destroy(world.Create());
    using (var read = world.Read()) {
      Assert.Equal(Vector3.One, read.Get<Velocity>(entity).Value);
    }

    world.SetResource(new Gravity { Y = 1 });
    runner.Run(default);
  }

  [Fact]
  public void Missing_resource_fails_even_when_no_entity_is_selected() {
    using var world = CreateWorld();
    var runner = TallyHealthSystem.Prepare(world);
    Assert.Throws<InvalidOperationException>(() => runner.Run(default));
    world.SetResource(new Tally());
    runner.Run(default);
    using var read = world.Read();
    Assert.Equal(0, read.Resource<Tally>().Rows);
  }

  [Fact]
  public void Resources_combine_with_an_entity_an_input_and_filters() {
    using var world = CreateWorld();
    var weak = world.Create();
    world.Add(weak, new Health(1));
    world.Add<Player>(weak);
    var strong = world.Create();
    world.Add(strong, new Health(40));
    world.Add<Player>(strong);
    var bystander = world.Create();
    world.Add(bystander, new Health(1));
    // The same type is a column, an input, and a resource; each has its own storage.
    world.SetResource(new Health(10));
    world.SetResource(new Tally());
    BoostPlayersSystem.Prepare(world).Run(default, new Health(5));
    using var read = world.Read();
    Assert.Equal(10, read.Get<Health>(weak).Value);
    Assert.Equal(45, read.Get<Health>(strong).Value);
    Assert.Equal(1, read.Get<Health>(bystander).Value);
    Assert.Equal(10, read.Resource<Health>().Value);
    Assert.Equal(new Tally { Rows = 2, Sum = 55 }, read.Resource<Tally>());
  }

  [Fact]
  public void System_with_only_resources_runs_once_per_selected_entity() {
    using var world = CreateWorld();
    world.Add(world.Create(), new Health(1));
    world.Add(world.Create(), new Health(1));
    world.Add(world.Create(), new Position(Vector3.One));
    world.SetResource(new Tally());
    CountHealthySystem.Prepare(world).Run(default);
    using var read = world.Read();
    Assert.Equal(2, read.Resource<Tally>().Rows);
  }

  [Fact]
  public void Warm_runner_with_resources_allocates_nothing() {
    using var world = CreateWorld();
    for (var index = 0; index < MANY; index++) world.Add(world.Create(), new Health(1));
    world.SetResource(new Tally());
    var runner = TallyHealthSystem.Prepare(world);
    TallyHealthSystem system = default;
    for (var iteration = 0; iteration < 128; iteration++) runner.Run(in system);
    // Retire unused allocation-context bytes outside the snapshot (dotnet/runtime#134724).
    GC.Collect(2, GCCollectionMode.Forced, true, false);
    var before = AllocationMeasurement.Start();
    for (var iteration = 0; iteration < 1000; iteration++) runner.Run(in system);
    var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
    Assert.Equal(0L, allocated);
    using var read = world.Read();
    Assert.Equal(1128L * MANY, read.Resource<Tally>().Rows);
  }

  private static World CreateWorld()
    => new RuntimeBuilder().AddModule<TestModule>().Build().CreateWorld();
}

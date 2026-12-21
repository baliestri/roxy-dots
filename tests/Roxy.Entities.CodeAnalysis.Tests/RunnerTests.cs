// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Runtime.CompilerServices;
using Roxy.Entities.CodeAnalysis.Tests.Fixtures;
using Roxy.Entities.CodeAnalysis.Tests.Harness;
using static Roxy.Entities.CodeAnalysis.Tests.Fixtures.GeneratedSystems;

namespace Roxy.Entities.CodeAnalysis.Tests;

public sealed class RunnerTests {
  private const int MANY = 1025;

  [Fact]
  public void Runner_updates_every_row_across_chunks_and_reuses_the_plan_for_other_configurations() {
    using var world = CreateWorld();
    var entities = CreateMovers(world, MANY);
    var runner = MovementSystem.Prepare(world);
    var delta = new DeltaTime(2);
    runner.Run(new MovementSystem(1), in delta);
    runner.Run(new MovementSystem(3), in delta);
    using var read = world.Read();
    for (var index = 0; index < entities.Length; index++) {
      Assert.Equal(new Vector3(index + 2 + 6), read.Get<Position>(entities[index]).Value);
      Assert.Equal(Vector3.One, read.Get<Velocity>(entities[index]).Value);
    }
  }

  [Fact]
  public void Inputs_are_copied_once_per_run() {
    using var world = CreateWorld();
    world.Create();
    var first = world.Create();
    world.Add(first, new Health(50));
    world.Add<Player>(first);
    var second = world.Create();
    world.Add(second, new Health(0));
    world.Add<Player>(second);
    // The input aliases the first row's column, which the kernel overwrites. The row stays alive, so the memory
    // is valid; a runner that re-read the input per row would feed the overwritten value to the second row.
    ref readonly var aliased = ref Unsafe.NullRef<Health>();
    using (var read = world.Read()) {
      aliased = ref read.Get<Health>(first);
    }

    TagPlayersSystem.Prepare(world).Run(default, in aliased, new Health(0));
    using var check = world.Read();
    Assert.Equal((int)first.Index + 50, check.Get<Health>(first).Value);
    Assert.Equal((int)second.Index + 50, check.Get<Health>(second).Value);
  }

  [Fact]
  public void Filters_entity_and_same_typed_inputs_are_honored() {
    using var world = CreateWorld();
    var player = world.Create();
    world.Add(player, new Health(0));
    world.Add<Player>(player);
    var frozen = world.Create();
    world.Add(frozen, new Health(0));
    world.Add<Player>(frozen);
    world.Add<Frozen>(frozen);
    var other = world.Create();
    world.Add(other, new Health(0));
    TagPlayersSystem.Prepare(world).Run(default, new Health(100), new Health(1));
    using var read = world.Read();
    Assert.Equal((int)player.Index + 99, read.Get<Health>(player).Value);
    Assert.Equal(0, read.Get<Health>(frozen).Value);
    Assert.Equal(0, read.Get<Health>(other).Value);
  }

  [Fact]
  public void System_without_columns_runs_once_per_selected_entity() {
    using var world = CreateWorld();
    world.Add(world.Create(), new Position(Vector3.One));
    world.Add(world.Create(), new Health(1));
    var both = world.Create();
    world.Add(both, new Position(Vector3.One));
    world.Add(both, new Health(1));
    world.Add(world.Create(), new Velocity(Vector3.One));
    world.Create();
    var count = new int[1];
    CountSystem.Prepare(world).Run(new CountSystem(count), new DeltaTime(1));
    Assert.Equal(3, count[0]);
  }

  [Fact]
  public void Archetypes_created_after_preparation_are_visited() {
    using var world = CreateWorld();
    var runner = ResetHealthSystem.Prepare(world);
    var plain = world.Create();
    world.Add(plain, new Health(5));
    var tagged = world.Create();
    world.Add(tagged, new Health(6));
    world.Add<Player>(tagged);
    runner.Run(default);
    using var read = world.Read();
    Assert.Equal(0, read.Get<Health>(plain).Value);
    Assert.Equal(0, read.Get<Health>(tagged).Value);
  }

  [Fact]
  public void Exception_in_execute_releases_access_and_keeps_earlier_writes() {
    using var world = CreateWorld();
    var first = world.Create();
    world.Add(first, new Health(0));
    var failing = world.Create();
    world.Add(failing, new Health(2));
    var runner = ThrowingSystem.Prepare(world);
    var exception = Assert.Throws<InvalidOperationException>(() => runner.Run(default));
    Assert.Equal("kernel failure", exception.Message);
    // Access was released: a structural change and a new scope both succeed.
    world.Destroy(world.Create());
    using var read = world.Read();
    Assert.Equal(3, read.Get<Health>(failing).Value);
    Assert.Equal(1, read.Get<Health>(first).Value);
  }

  [Fact]
  public void Writing_runner_conflicts_with_active_scopes_and_reading_runner_shares_them() {
    using var world = CreateWorld();
    world.Add(world.Create(), new Health(4));
    var writer = ResetHealthSystem.Prepare(world);
    var total = new long[1];
    var reader = SumHealthSystem.Prepare(world);
    using (world.Read()) {
      Assert.Throws<InvalidOperationException>(() => writer.Run(default));
      reader.Run(new SumHealthSystem(total));
    }

    using (world.Write()) {
      Assert.Throws<InvalidOperationException>(() => reader.Run(new SumHealthSystem(total)));
    }

    Assert.Equal(4, total[0]);
    writer.Run(default);
    reader.Run(new SumHealthSystem(total));
    Assert.Equal(4, total[0]);
  }

  [Fact]
  [SuppressMessage("ReSharper", "DisposeOnUsingVariable",
    Justification = "The World is disposed early to check runner behavior afterwards; using keeps cleanup on failure.")]
  public void Preparation_and_run_validate_the_world() {
    Assert.Throws<ArgumentNullException>(() => MovementSystem.Prepare(null!));
    using var missing = new RuntimeBuilder().RegisterComponent<Position>("Position").Build().CreateWorld();
    Assert.Throws<InvalidOperationException>(() => MovementSystem.Prepare(missing));
    using var world = CreateWorld();
    var runner = ResetHealthSystem.Prepare(world);
    world.Dispose();
    Assert.Throws<ObjectDisposedException>(() => runner.Run(default));
    Assert.Throws<ObjectDisposedException>(() => ResetHealthSystem.Prepare(world));
  }

  [Fact]
  public void Warm_runner_allocates_nothing() {
    using var world = CreateWorld();
    for (var index = 0; index < MANY; index++) world.Add(world.Create(), new Health(1));
    var runner = SumHealthSystem.Prepare(world);
    var total = new long[1];
    var system = new SumHealthSystem(total);
    for (var iteration = 0; iteration < 128; iteration++) runner.Run(in system);
    // Retire unused allocation-context bytes outside the snapshot (dotnet/runtime#134724).
    GC.Collect(2, GCCollectionMode.Forced, true, false);
    var before = AllocationMeasurement.Start();
    for (var iteration = 0; iteration < 1000; iteration++) runner.Run(in system);
    var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
    Assert.Equal(0L, allocated);
    Assert.Equal(1128L * MANY, total[0]);
  }

  private static World CreateWorld()
    => new RuntimeBuilder().AddModule<TestModule>().Build().CreateWorld();

  private static Entity[] CreateMovers(World world, int count) {
    var entities = new Entity[count];
    for (var index = 0; index < count; index++) {
      entities[index] = world.Create();
      world.Add(entities[index], new Position(new Vector3(index)));
      world.Add(entities[index], new Velocity(Vector3.One));
    }

    return entities;
  }
}

// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Globalization;
using System.Numerics;
using Roxy.Entities.CodeAnalysis.Tests.Fixtures;
using Roxy.Entities.CodeAnalysis.Tests.Harness;
using static Roxy.Entities.CodeAnalysis.Tests.Fixtures.GeneratedSystems;
using static Roxy.Entities.CodeAnalysis.Tests.Fixtures.ResourceSystems;
using static Roxy.Entities.CodeAnalysis.Tests.Fixtures.ScheduledSystems;

namespace Roxy.Entities.CodeAnalysis.Tests;

/// <summary>Exercises generated systems inside a schedule, and which systems the generator makes schedulable.</summary>
public sealed class ScheduledSystemTests {
  private const string PREAMBLE = """
    using Roxy.Entities;
    [Component] public struct Position : IComponent { public float X; }
    public struct Step { public float Value; }
    [System] public readonly partial struct Plain : ISystem { public void Execute(ref Position p) { } }
    [System] public readonly partial struct Recording : ISystem { public void Execute(in Position p, CommandBuffer c) { } }
    [System] public readonly partial struct WithInput : ISystem { public void Execute(ref Position p, [Input] in Step s) { } }

    """;

  [Fact]
  public void Generated_systems_run_in_a_schedule_and_spawned_entities_reach_the_next_group() {
    using var world = CreateWorld();
    for (var index = 0; index < 3; index++) {
      var player = world.Create();
      world.Add(player, new Position(new Vector3(index, 0, 0)));
      world.Add<Player>(player);
    }

    world.SetResource(new Tally());
    using var schedule = world.Schedule()
      .Group("Spawn", group => group.Add<SpawnPerPlayerSystem>().Add<CountPositionsSystem>())
      .Group("Count", group => group.Add<CountPositionsSystem>())
      .Build();

    schedule.Run();

    Assert.Equal(6u, world.EntityCount);
    using var read = world.Read();
    // Inside the spawning group only the three players exist; the next group also sees the three spawned.
    Assert.Equal(3 + 6, read.Resource<Tally>().Rows);
  }

  [Fact]
  public void Schedule_runs_the_value_each_system_was_added_with() {
    using var world = CreateWorld();
    var entity = world.Create();
    world.Add(entity, new Health(0));
    using var schedule = world.Schedule()
      .Group("Health", group => group.Add<AddHealthSystem>().Add(new AddHealthSystem(9)).Add<AddHealthSystem>())
      .Build();
    schedule.Run();
    schedule.Run();
    using var read = world.Read();
    // The default value adds one and the configured one adds ten, twice.
    Assert.Equal(24, read.Get<Health>(entity).Value);
  }

  [Fact]
  public void Systems_with_and_without_a_buffer_share_a_group() {
    using var world = CreateWorld();
    var dead = world.Create();
    world.Add(dead, new Health(-1));
    var alive = world.Create();
    world.Add(alive, new Health(5));
    using var schedule = world.Schedule()
      .Group("Reap", group => group.Add<AddHealthSystem>().Add<ReapSystem>().Add<AddHealthSystem>())
      .Build();
    schedule.Run();
    // The first system brings the dead entity to zero, the second records its destruction, and the destruction
    // only happens when the group ends, after the third system still saw the entity.
    Assert.False(world.Exists(dead));
    using var read = world.Read();
    Assert.Equal(7, read.Get<Health>(alive).Value);
  }

  [Fact]
  public void One_system_can_be_added_to_several_schedules_of_a_World() {
    using var world = CreateWorld();
    var entity = world.Create();
    world.Add(entity, new Health(0));
    using var first = world.Schedule().Group("A", group => group.Add<AddHealthSystem>()).Build();
    using var second = world.Schedule().Group("A", group => group.Add(new AddHealthSystem(1))).Build();
    first.Run();
    second.Run();
    using var read = world.Read();
    Assert.Equal(3, read.Get<Health>(entity).Value);
  }

  [Fact]
  public void Missing_resource_fails_the_run_like_any_system_failure() {
    using var world = CreateWorld();
    world.Add(world.Create(), new Position(Vector3.Zero));
    using var schedule = world.Schedule().Group("Count", group => group.Add<CountPositionsSystem>()).Build();
    Assert.Throws<InvalidOperationException>(schedule.Run);
    world.SetResource(new Tally());
    schedule.Run();
    using var read = world.Read();
    Assert.Equal(1, read.Resource<Tally>().Rows);
  }

  [Fact]
  public void Preparation_failure_of_a_generated_system_fails_the_build_of_the_schedule() {
    using var world = new RuntimeBuilder().RegisterComponent<Position>("Position").Build().CreateWorld();
    var builder = world.Schedule().Group("Health", group => group.Add<AddHealthSystem>());
    Assert.Throws<InvalidOperationException>(builder.Build);
  }

  [Fact]
  public void Only_systems_without_inputs_implement_the_scheduling_contract() {
    Assert.True(typeof(ISchedulable<AddHealthSystem>).IsAssignableFrom(typeof(AddHealthSystem)));
    Assert.True(typeof(ISchedulable<SpawnPerPlayerSystem>).IsAssignableFrom(typeof(SpawnPerPlayerSystem)));
    Assert.True(typeof(ISchedulable<CountPositionsSystem>).IsAssignableFrom(typeof(CountPositionsSystem)));
    Assert.DoesNotContain(typeof(MovementSystem).GetInterfaces(), IsSchedulingContract);
    Assert.DoesNotContain(typeof(SpawnScaledSystem).GetInterfaces(), IsSchedulingContract);
  }

  private static bool IsSchedulingContract(Type candidate)
    => candidate.IsGenericType && candidate.GetGenericTypeDefinition() == typeof(ISchedulable<>);

  [Theory]
  [InlineData("Plain", true)]
  [InlineData("Recording", true)]
  [InlineData("WithInput", false)]
  public void Adding_a_system_to_a_schedule_compiles_only_without_inputs(string system, bool compiles) {
    var usage = "public static class Usage { public static Schedule Build(World world) => world.Schedule()" +
                ".Group(\"g\", group => group.Add<" + system + ">()).Build(); }";
    var (output, _) = GeneratorHarness.RunGenerator(GeneratorHarness.Compile(PREAMBLE + usage));
    var errors = GeneratorHarness.Errors(output);
    if (compiles) {
      Assert.Empty(errors);
      return;
    }

    // The compiler rejects the type argument because the system does not satisfy the constraint of Add.
    var error = Assert.Single(errors);
    Assert.Equal("CS0315", error.Id);
    Assert.Contains("ISchedulable", error.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
  }

  [Theory]
  [InlineData("Plain", true, "__runner.Run(in __system);")]
  [InlineData("Recording", true, "__runner.Run(in __system, commands);")]
  [InlineData("WithInput", false, "")]
  public void Generated_text_implements_the_contract_explicitly_and_passes_the_buffer_only_when_asked(
    string system, bool schedulable, string call) {
    var (output, result) = GeneratorHarness.RunGenerator(GeneratorHarness.Compile(PREAMBLE));
    Assert.Empty(GeneratorHarness.Errors(output));
    var text = result.GeneratedTrees.Single(tree
      => tree.FilePath.EndsWith(system + ".Runner.g.cs", StringComparison.Ordinal)).ToString();
    Assert.Equal(schedulable,
      text.Contains("partial struct " + system + " : global::Roxy.Entities.ISchedulable<" + system + ">",
        StringComparison.Ordinal));
    Assert.Equal(schedulable,
      text.Contains("global::Roxy.Entities.ISchedulable<" + system + ">.Schedule(", StringComparison.Ordinal));
    if (schedulable) {
      Assert.Contains(call, text, StringComparison.Ordinal);
    }
  }

  [Fact]
  public void Warm_schedule_of_generated_systems_allocates_nothing() {
    using var world = CreateWorld();
    for (var index = 0; index < 1025; index++) world.Add(world.Create(), new Health(0));
    using var schedule = world.Schedule()
      .Group("A", group => group.Add<AddHealthSystem>().Add<ReapSystem>())
      .Group("B", group => group.Add(new AddHealthSystem(1)))
      .Build();
    for (var iteration = 0; iteration < 128; iteration++) schedule.Run();
    // Retire unused allocation-context bytes outside the snapshot (dotnet/runtime#134724).
    GC.Collect(2, GCCollectionMode.Forced, true, false);
    var before = GC.GetAllocatedBytesForCurrentThread();
    for (var iteration = 0; iteration < 1000; iteration++) schedule.Run();
    var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
    Assert.Equal(0L, allocated);
    Assert.Equal(1025u, world.EntityCount);
  }

  private static World CreateWorld()
    => new RuntimeBuilder().AddModule<TestModule>().Build().CreateWorld();
}

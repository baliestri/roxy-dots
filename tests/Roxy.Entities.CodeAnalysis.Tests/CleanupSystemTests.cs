// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Globalization;
using System.Numerics;
using Microsoft.CodeAnalysis;
using Roxy.Entities.CodeAnalysis.Tests.Fixtures;
using Roxy.Entities.CodeAnalysis.Tests.Harness;
using static Roxy.Entities.CodeAnalysis.Tests.Fixtures.CleanupSystems;

namespace Roxy.Entities.CodeAnalysis.Tests;

/// <summary>Exercises the declaration of cleanup components and generated systems that release what they hold.</summary>
public sealed class CleanupSystemTests {
  private const string MODULE = "using Roxy.Entities;\n[Module] public partial struct M;\n";
  private const int MANY = 3000;

  [Theory]
  [InlineData("[Component] public struct A : ICleanupComponent, IEnableableComponent { public int X; }")]
  [InlineData("[Component] public struct A : IEnableableComponent, ICleanupComponent { public int X; }")]
  [InlineData("[Component] public record struct A(int X) : ICleanupComponent, IEnableableComponent;")]
  [InlineData("[Tag] public struct A : ICleanupComponent, IEnableableComponent;")]
  [InlineData("public interface IBoth : ICleanupComponent, IEnableableComponent;\n[Tag] public struct A : IBoth;")]
  public async Task A_cleanup_component_that_can_be_disabled_is_reported_and_not_registered(string source) {
    var compilation = GeneratorHarness.Compile(MODULE + source);

    var diagnostic = Assert.Single(await GeneratorHarness.AnalyzeAsync(compilation,
      TestContext.Current.CancellationToken));

    Assert.Equal("ROXY0012", diagnostic.Id);
    Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
    Assert.Contains("'A'", diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
    Assert.DoesNotContain("builder.Register",
      Assert.Single(GeneratorHarness.RunGenerator(compilation).Result.GeneratedTrees).ToString(),
      StringComparison.Ordinal);
  }

  [Theory]
  [InlineData("[Component] public struct A : ICleanupComponent { public int X; }", "RegisterComponent<global::A>")]
  [InlineData("[Tag] public struct A : ICleanupComponent;", "RegisterTag<global::A>")]
  [InlineData("[BufferElement] public struct A : IBufferElement, ICleanupComponent { public int X; }",
    "RegisterBuffer<global::A>")]
  [InlineData("[Component] public struct A : IEnableableComponent { public int X; }", "RegisterComponent<global::A>")]
  public async Task Either_interface_alone_is_registered(string source, string expected) {
    var compilation = GeneratorHarness.Compile(MODULE + source);
    Assert.Empty(await GeneratorHarness.AnalyzeAsync(compilation, TestContext.Current.CancellationToken));

    var (output, result) = GeneratorHarness.RunGenerator(compilation);

    Assert.Empty(GeneratorHarness.Errors(output));
    Assert.Contains(expected, Assert.Single(result.GeneratedTrees).ToString(), StringComparison.Ordinal);
  }

  [Theory]
  [InlineData("ROXY0001", "[Component] public struct A : IDisposable { public void Dispose() { } }")]
  [InlineData("ROXY0002", "public struct A : ICleanupComponent { public int X; }")]
  [InlineData("ROXY0011",
    "[BufferElement] public struct A : IBufferElement, ICleanupComponent, IEnableableComponent { public int X; }")]
  public async Task The_other_rules_are_the_same_for_a_cleanup_component(string id, string source) {
    var compilation = GeneratorHarness.Compile("using System;\n" + MODULE + source);

    Assert.Equal(id, Assert.Single(await GeneratorHarness.AnalyzeAsync(compilation,
      TestContext.Current.CancellationToken)).Id);
  }

  [Fact]
  public void A_schedule_creates_and_releases_what_the_entities_hold() {
    var physics = new Physics();
    using var world = CreateWorld(null);
    var entities = CreateMany(world);
    using var schedule = world.Schedule()
      .Group("Create", group => group.Add(new CreateBodies(physics)))
      .Group("Release", group => group.Add(new ReleaseBodies(physics)))
      .Build();
    schedule.Run();
    Assert.Equal(MANY, physics.Count);

    for (var index = 0; index < MANY; index += 3) world.Destroy(entities[index]);
    Assert.Equal(MANY / 3u, world.GetStatistics().AwaitingCleanupCount);
    schedule.Run();

    Assert.Equal(MANY - MANY / 3, physics.Count);
    Assert.Equal(0u, world.GetStatistics().AwaitingCleanupCount);
    // A living entity that loses its position is not released by this system.
    world.Remove<Position>(entities[1]);
    schedule.Run();
    Assert.Equal(MANY - MANY / 3, physics.Count);
    Assert.True(world.Exists(entities[1]));
  }

  [Fact]
  public void A_filter_on_what_is_missing_also_releases_for_the_living() {
    var physics = new Physics();
    using var world = CreateWorld(null);
    var entities = CreateMany(world);
    using var schedule = world.Schedule()
      .Group("Create", group => group.Add(new CreateBodies(physics)))
      .Group("Release", group => group.Add(new ReleaseOrphans(physics)))
      .Build();
    schedule.Run();

    world.Destroy(entities[0]);
    world.Remove<Position>(entities[1]);
    schedule.Run();

    Assert.Equal(MANY - 2, physics.Count);
    Assert.False(world.IsAwaitingCleanup(entities[0]));
    Assert.True(world.Exists(entities[1]));
  }

  [Theory]
  [InlineData(3)]
  [InlineData(0)]
  [InlineData(-1)]
  public void A_parallel_system_selects_only_the_destroyed(int workers) {
    using var pool = workers < 0 ? null : new WorkerPool(workers);
    using var world = CreateWorld(pool);
    var entities = CreateMany(world);
    for (var index = 0; index < MANY; index++) {
      world.Add(entities[index], new Body(index));
      if (index % 2 != 0) {
        world.Destroy(entities[index]);
      }
    }

    MarkParallel.Prepare(world).Run(default);

    using var read = world.Read();
    for (var index = 0; index < MANY; index++)
      Assert.Equal(new Body(index % 2 != 0 ? -index : index), read.Get<Body>(entities[index]));
  }

  [Fact]
  public void A_system_that_requires_nothing_runs_for_the_living() {
    using var world = CreateWorld(null);
    world.SetResource(new ResourceSystems.Tally());
    var entities = CreateMany(world);
    world.Create();
    world.Add(entities[0], new Body(1));
    world.Destroy(entities[0]);

    CountSystem.Prepare(world).Run(default);

    using var read = world.Read();
    // One that has a position was destroyed, and the one that has none counts twice.
    Assert.Equal(MANY - 1 + 2, (int)read.Resource<ResourceSystems.Tally>().Rows);
  }

  private static World CreateWorld(WorkerPool? pool) {
    var builder = new RuntimeBuilder().AddModule<TestModule>();
    return (pool is null ? builder : builder.UseWorkers(pool)).Build().CreateWorld();
  }

  private static Entity[] CreateMany(World world) {
    var entities = new Entity[MANY];
    for (var index = 0; index < MANY; index++) {
      entities[index] = world.Create();
      world.Add(entities[index], new Position(new Vector3(index)));
    }

    return entities;
  }
}

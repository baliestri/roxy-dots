// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Globalization;
using System.Numerics;
using Microsoft.CodeAnalysis;
using Roxy.Entities.CodeAnalysis.Tests.Fixtures;
using Roxy.Entities.CodeAnalysis.Tests.Harness;
using static Roxy.Entities.CodeAnalysis.Tests.Fixtures.LookupSystems;

namespace Roxy.Entities.CodeAnalysis.Tests;

/// <summary>Exercises lookups taken as parameters of Execute: runners, declared access, and errors.</summary>
public sealed class LookupParameterTests {
  private const int MANY = 6000;

  private const string PREAMBLE = """
    using Roxy.Entities;
    [Component] public struct Position : IComponent { public float X; }
    [Component] public struct Armor : IComponent { public int Points; }
    [Tag] public struct Player : IComponent;
    public struct Step { public float Value; }

    """;

  public static TheoryData<string, string, string> InvalidCases
    => new() {
      { "ROXY0116", "", "ref Position p, in ReadLookup<Armor> a" },
      { "ROXY0116", "", "ref Position p, ref WriteLookup<Armor> a" },
      { "ROXY0106", "", "ref Position p, WriteLookup<Player> a" },
      { "ROXY0105", "", "ref Position p, ReadLookup<Armor> first, ReadLookup<Armor> a" },
      { "ROXY0105", "", "ref Position p, WriteLookup<Armor> first, WriteLookup<Armor> a" },
      { "ROXY0126", "", "in Armor armor, WriteLookup<Armor> a" },
      { "ROXY0126", "", "WriteLookup<Armor> a, ref Armor armor" },
      { "ROXY0126", "", "OptionalRead<Armor> armor, WriteLookup<Armor> a" },
      { "ROXY0126", "", "WriteLookup<Armor> a, OptionalWrite<Armor> armor" },
      { "ROXY0126", "[WithChanged<Armor>]", "ref Position p, WriteLookup<Armor> a" },
      { "ROXY0126", "", "WriteLookup<Armor> a, ReadLookup<Armor> other" },
      { "ROXY0126", "", "ReadLookup<Armor> other, WriteLookup<Armor> a" },
      { "ROXY0126", "", "ReadLookup<Armor> a, ref Armor armor" },
      { "ROXY0126", "", "OptionalWrite<Armor> armor, ReadLookup<Armor> a" },
      { "ROXY0127", "[Parallel]", "ref Position p, WriteLookup<Armor> a" }
    };

  [Fact]
  public void A_system_writes_the_component_of_another_entity() {
    using var world = CreateWorld(null);
    var node = world.Create();
    world.Add(node, new Health(10));
    var stunned = world.Create();
    world.Add(stunned, new Health(10));
    world.Add(stunned, new Stunned(1));
    var first = Source(world, node);
    var second = Source(world, node);
    var blocked = Source(world, stunned);
    var lost = Source(world, default);
    DrainSystem.Prepare(world).Run(default);
    using var read = world.Read();
    Assert.Equal(8, read.Get<Health>(node).Value);
    Assert.Equal(10, read.Get<Health>(stunned).Value);
    Assert.Equal((1, 1, 0, 0), (Seen(read, first), Seen(read, second), Seen(read, blocked), Seen(read, lost)));
  }

  [Theory]
  [InlineData(3)]
  [InlineData(0)]
  [InlineData(-1)]
  public void A_parallel_system_reads_the_component_of_another_entity(int workers) {
    using var pool = workers < 0 ? null : new WorkerPool(workers);
    using var world = CreateWorld(pool);
    var sources = new Entity[MANY];
    for (var index = 0; index < MANY; index++) {
      var target = world.Create();
      if (index % 3 != 0) {
        world.Add(target, new Health(index));
      }

      sources[index] = Source(world, target);
    }

    MirrorSystem.Prepare(world).Run(default);
    using var read = world.Read();
    for (var index = 0; index < MANY; index++) Assert.Equal(index % 3 != 0 ? index : -1, Seen(read, sources[index]));
  }

  [Theory]
  [InlineData(3)]
  [InlineData(0)]
  public void A_concurrent_group_keeps_a_reader_after_the_writer_of_what_it_looks_up(int workers) {
    using var pool = new WorkerPool(workers);
    using var world = CreateWorld(pool);
    var node = world.Create();
    world.Add(node, new Health(MANY));
    var source = default(Entity);
    for (var index = 0; index < MANY; index++) source = Source(world, node);
    using var schedule = world.Schedule()
      .Group("Simulation", static group => group.RunConcurrently().Add<DrainSystem>().Add<MirrorSystem>())
      .Build();
    schedule.Run();
    using var read = world.Read();
    Assert.Equal(0, read.Get<Health>(node).Value);
    Assert.Equal(0, Seen(read, source));
  }

  [Fact]
  public void A_filtered_system_of_a_later_group_sees_what_a_lookup_wrote() {
    using var world = CreateWorld(null);
    world.SetResource(new ResourceSystems.Tally());
    var node = world.Create();
    world.Add(node, new Health(10));
    var source = Source(world, node);
    using var schedule = world.Schedule()
      .Group("Simulation", static group => group.Add<DrainSystem>())
      .Group("Report", static group => group.Add<WatchSystem>())
      .Build();
    schedule.Run();
    schedule.Run();
    Assert.Equal(2, Rows(world));
    // Without a target nothing is found, so nothing counts as changed.
    using (var write = world.Write()) {
      write.Get<Target>(source) = default;
    }

    schedule.Run();
    Assert.Equal(2, Rows(world));
  }

  [Fact]
  public void Warm_runner_with_lookups_allocates_nothing() {
    using var world = CreateWorld(null);
    var node = world.Create();
    world.Add(node, new Health(int.MaxValue));
    for (var index = 0; index < 1025; index++) Source(world, node);
    var runner = DrainSystem.Prepare(world);
    for (var iteration = 0; iteration < 128; iteration++) runner.Run(default);
    var before = AllocationMeasurement.Start();
    for (var iteration = 0; iteration < 256; iteration++) runner.Run(default);
    var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
    Assert.Equal(0L, allocated);
  }

  [Theory]
  [MemberData(nameof(InvalidCases))]
  public async Task Invalid_lookup_reports_its_error_and_generates_no_runner(string id, string attributes,
    string parameters) {
    var token = TestContext.Current.CancellationToken;
    var compilation = GeneratorHarness.Compile(PREAMBLE + System(attributes, parameters));
    var diagnostic = Assert.Single(await GeneratorHarness.AnalyzeAsync(compilation, token));
    Assert.Equal(id, diagnostic.Id);
    Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
    var text = await diagnostic.Location.SourceTree!.GetTextAsync(token);
    Assert.Equal("a", text.ToString(diagnostic.Location.SourceSpan));
    Assert.Contains("'a'", diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
    Assert.Empty(GeneratorHarness.RunGenerator(compilation).Result.GeneratedTrees);
  }

  [Theory]
  [InlineData("", "in Armor armor, ReadLookup<Armor> a")]
  [InlineData("", "OptionalRead<Armor> armor, ReadLookup<Armor> a")]
  [InlineData("[WithChanged<Armor>]", "ref Position p, ReadLookup<Armor> a")]
  [InlineData("[WithAll<Armor>]", "Entity e, WriteLookup<Armor> a")]
  [InlineData("[WithAny<Armor>][WithAny<Player>]", "ref Position p, WriteLookup<Armor> a")]
  [InlineData("[WithNone<Armor>]", "ref Position p, WriteLookup<Armor> a")]
  [InlineData("[Parallel]", "ref Position p, ReadLookup<Armor> a, ReadLookup<Player> b, CommandBuffer c")]
  [InlineData("", "ReadLookup<Player> a, WriteLookup<Armor> b, [Input] in Step s, [Resource] in Armor best")]
  public async Task Valid_lookups_report_nothing_and_generate_a_runner_that_compiles(string attributes,
    string parameters) {
    var compilation = GeneratorHarness.Compile(PREAMBLE + System(attributes, parameters));
    Assert.Empty(await GeneratorHarness.AnalyzeAsync(compilation, TestContext.Current.CancellationToken));
    var (output, result) = GeneratorHarness.RunGenerator(compilation);
    Assert.Single(result.GeneratedTrees);
    Assert.Empty(GeneratorHarness.Errors(output));
  }

  [Theory]
  [InlineData("ReadLookup<Broken> a")]
  [InlineData("WriteLookup<Broken> a")]
  public async Task Lookup_of_an_invalid_component_reports_only_the_error_of_the_component(string parameters) {
    var compilation = GeneratorHarness.Compile(PREAMBLE +
                                               "public struct Broken : IComponent { public int X; }" +
                                               System("", parameters));
    var diagnostic = Assert.Single(await GeneratorHarness.AnalyzeAsync(compilation,
      TestContext.Current.CancellationToken));
    Assert.Equal("ROXY0002", diagnostic.Id);
    Assert.Empty(GeneratorHarness.RunGenerator(compilation).Result.GeneratedTrees);
  }

  [Theory]
  [InlineData("", "in Position p, ReadLookup<Armor> a", "Read")]
  [InlineData("", "in Position p, WriteLookup<Armor> a", "Write")]
  [InlineData("[Parallel]", "in Position p, ReadLookup<Armor> a", "Read")]
  public void Runner_takes_each_lookup_once_per_chunk_and_declares_its_access(string attributes, string parameters,
    string access) {
    var (output, result) = GeneratorHarness.RunGenerator(
      GeneratorHarness.Compile(PREAMBLE + System(attributes, parameters)));
    Assert.Empty(GeneratorHarness.Errors(output));
    var text = Assert.Single(result.GeneratedTrees).ToString();
    Assert.Contains("." + access + "Lookup<global::Armor>()", text, StringComparison.Ordinal);
    Assert.Contains("uery.Lookup<global::Armor>();", text, StringComparison.Ordinal);
    Assert.Contains("__query." + access + "();", text, StringComparison.Ordinal);
    Assert.Contains("access." + access + "<global::Armor>();", text, StringComparison.Ordinal);
    var taken = text.IndexOf("var __lookup0 = __chunk." + access + "Lookup(__lookupHandle0);",
      StringComparison.Ordinal);
    Assert.True(taken >= 0, text);
    Assert.True(taken < text.IndexOf("for (var __row", StringComparison.Ordinal), text);
    Assert.Contains("__kernel.Execute(in __span0[__row], __lookup0);", text, StringComparison.Ordinal);
  }

  private static World CreateWorld(WorkerPool? pool) {
    var builder = new RuntimeBuilder().AddModule<TestModule>();
    return (pool is null ? builder : builder.UseWorkers(pool)).Build().CreateWorld();
  }

  private static Entity Source(World world, Entity target) {
    var source = world.Create();
    world.Add(source, new Target(target));
    world.Add(source, new Velocity(Vector3.Zero));
    return source;
  }

  private static int Rows(World world) {
    using var read = world.Read();
    return (int)read.Resource<ResourceSystems.Tally>().Rows;
  }

  private static int Seen(ReadScope read, Entity source)
    => (int)read.Get<Velocity>(source).Value.X;

  private static string System(string attributes, string parameters)
    => $"[System] {attributes} public readonly partial struct S : ISystem {{ public void Execute({parameters}) {{ }} }}";
}

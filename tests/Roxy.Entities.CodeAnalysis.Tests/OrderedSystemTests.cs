// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.CodeAnalysis.Classification;
using Roxy.Entities.CodeAnalysis.Tests.Fixtures;
using Roxy.Entities.CodeAnalysis.Tests.Harness;
using static Roxy.Entities.CodeAnalysis.Tests.Fixtures.OrderedSystems;

namespace Roxy.Entities.CodeAnalysis.Tests;

/// <summary>
///   Exercises systems that declare with attributes where they run in a group of a schedule, and the order
///   declaration the generator writes for them.
/// </summary>
public sealed class OrderedSystemTests {
  private const string PREAMBLE = """
    using Roxy.Entities;
    [Component] public struct Position : IComponent { public float X; }
    public struct Step { public float Value; }
    [System] public readonly partial struct First : ISystem { public void Execute(ref Position p) { } }
    [System] public readonly partial struct Last : ISystem { public void Execute(ref Position p) { } }

    """;

  [Fact]
  public void Systems_added_backwards_run_in_the_order_their_attributes_declare() {
    using var world = CreateWorld();
    world.Add(world.Create(), new Health(1));
    world.SetResource(new Trace());
    using var schedule = world.Schedule()
      .Group("Steps", static group => group
        .Add<StepFourSystem>()
        .Add<StepThreeSystem>()
        .Add<StepTwoSystem>()
        .Add<StepOneSystem>())
      .Build();
    schedule.Run();
    using var read = world.Read();
    Assert.Equal(1234, read.Resource<Trace>().Digits);
  }

  [Fact]
  public void Systems_without_a_relation_keep_the_order_they_were_added_in() {
    using var world = CreateWorld();
    world.Add(world.Create(), new Health(1));
    world.SetResource(new Trace());
    // Four and One are not related, and Two only waits for One.
    using var schedule = world.Schedule()
      .Group("Steps", static group => group.Add<StepTwoSystem>().Add<StepFourSystem>().Add<StepOneSystem>())
      .Build();
    schedule.Run();
    using var read = world.Read();
    Assert.Equal(412, read.Resource<Trace>().Digits);
  }

  [Fact]
  public void A_cycle_between_generated_systems_fails_when_the_schedule_is_built() {
    using var world = CreateWorld();
    var builder = world.Schedule().Group("Loop", static group => group.Add<PingSystem>().Add<PongSystem>());
    var exception = Assert.Throws<ScheduleOrderException>(builder.Build);
    Assert.Equal("Loop", exception.Group);
    Assert.Equal([typeof(PingSystem), typeof(PongSystem), typeof(PingSystem)], exception.Systems);
    // Apart, each of them is fine.
    using var alone = world.Schedule().Group("Ping", static group => group.Add<PingSystem>()).Build();
  }

  [Fact]
  public void Order_declaration_is_generated_sorted_and_only_for_systems_that_declare_one() {
    var compilation = GeneratorHarness.Compile(PREAMBLE + System(
                                                 "[RunBefore<Last>][RunAfter<First>][RunBefore<First2>]",
                                                 "ref Position p") +
                                               " [System] public readonly partial struct First2 : ISystem { public void Execute(ref Position p) { } }");
    var (output, result) = GeneratorHarness.RunGenerator(compilation);
    Assert.Empty(GeneratorHarness.Errors(output));
    var texts = result.GeneratedTrees.ToDictionary(static tree => Path.GetFileName(tree.FilePath),
      static tree => tree.ToString(), StringComparer.Ordinal);
    var ordered = texts.Single(static pair => pair.Key.StartsWith("S.", StringComparison.Ordinal)).Value;
    Assert.Contains(
      "static void global::Roxy.Entities.ISchedulable<S>.DeclareOrder(global::Roxy.Entities.ScheduleOrder order)",
      ordered, StringComparison.Ordinal);
    var after = ordered.IndexOf("order.After<global::First>();", StringComparison.Ordinal);
    var beforeFirst2 = ordered.IndexOf("order.Before<global::First2>();", StringComparison.Ordinal);
    var beforeLast = ordered.IndexOf("order.Before<global::Last>();", StringComparison.Ordinal);
    Assert.True(after >= 0 && after < beforeFirst2 && beforeFirst2 < beforeLast, ordered);
    // A system that declares nothing keeps the default of the interface.
    var plain = texts.Single(static pair => pair.Key.StartsWith("First.", StringComparison.Ordinal)).Value;
    Assert.DoesNotContain("DeclareOrder", plain, StringComparison.Ordinal);
    Assert.DoesNotContain("ScheduleOrder", plain, StringComparison.Ordinal);
  }

  [Fact]
  public void A_system_that_cannot_be_scheduled_gets_no_order_declaration() {
    var compilation = GeneratorHarness.Compile(PREAMBLE + System("[RunAfter<First>]",
      "ref Position p, [Input] in Step s"));
    var (output, result) = GeneratorHarness.RunGenerator(compilation);
    Assert.Empty(GeneratorHarness.Errors(output));
    var text = result.GeneratedTrees.Single(static tree
      => Path.GetFileName(tree.FilePath).StartsWith("S.", StringComparison.Ordinal)).ToString();
    Assert.DoesNotContain("DeclareOrder", text, StringComparison.Ordinal);
    Assert.DoesNotContain("ISchedulable", text, StringComparison.Ordinal);
  }

  [Fact]
  public void Constraints_are_modeled_sorted_and_without_repetition() {
    // A repeated constraint is harmless: it is one constraint.
    var compilation = GeneratorHarness.Compile(PREAMBLE + System(
                                                 "[RunAfter<Middle>][RunAfter<First>][RunAfter<Middle>][RunBefore<Last>]",
                                                 "ref Position p") +
                                               " [System] public readonly partial struct Middle : ISystem { public void Execute(ref Position p) { } }");
    var model = SystemClassifier.Classify(compilation.GetTypeByMetadataName("S")!,
      TestContext.Current.CancellationToken).Model!;
    Assert.Equal(["global::First", "global::Middle"], model.RunAfter, StringComparer.Ordinal);
    Assert.Equal(["global::Last"], model.RunBefore, StringComparer.Ordinal);
    // A system that declares nothing has empty lists, not missing ones.
    var plain = SystemClassifier.Classify(compilation.GetTypeByMetadataName("First")!,
      TestContext.Current.CancellationToken).Model!;
    Assert.Empty(plain.RunAfter);
    Assert.Empty(plain.RunBefore);
  }

  private static string System(string attributes, string parameters)
    => "[System]" + attributes + " public readonly partial struct S : ISystem { public void Execute(" + parameters +
       ") { } }";

  private static World CreateWorld()
    => new RuntimeBuilder().AddModule<TestModule>().Build().CreateWorld();
}

// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using static Roxy.Entities.Tests.Schedules.UnorderableSystems;

namespace Roxy.Entities.Tests.Schedules;

/// <summary>
///   Exercises the schedules whose declared order cannot be satisfied: building one fails before any system is
///   prepared, and says which systems and groups are involved.
/// </summary>
public sealed class ScheduleOrderFailureTests {
  [Fact]
  public void A_cycle_of_two_fails_with_its_path() {
    var probe = new Probe();
    using var world = CreateRuntime().CreateWorld();
    var builder = world.Schedule()
      .Group("Loop", group => group.Add(new CycleA(probe)).Add(new CycleB(probe)));
    var exception = Assert.Throws<ScheduleOrderException>(builder.Build);
    Assert.Equal("Loop", exception.Group);
    Assert.Null(exception.OtherGroup);
    // Each system of the path runs before the next one, and the path ends where it began.
    Assert.Equal([typeof(CycleA), typeof(CycleB), typeof(CycleA)], exception.Systems);
    Assert.Contains("'Loop'", exception.Message, StringComparison.Ordinal);
    Assert.Contains("CycleA -> CycleB -> CycleA", exception.Message, StringComparison.Ordinal);
    Assert.Equal(0, probe.Prepared);
  }

  [Fact]
  public void A_cycle_of_three_fails_with_its_path_and_without_the_systems_that_only_wait_for_it() {
    var probe = new Probe();
    using var world = CreateRuntime().CreateWorld();
    var builder = world.Schedule()
      .Group("Fine", group => group.Add(new Anchor(probe)))
      .Group("Ring", group => group
        .Add(new AfterRing(probe))
        .Add(new Ring3(probe))
        .Add(new Ring1(probe))
        .Add(new Anchor(probe))
        .Add(new Ring2(probe)));
    var exception = Assert.Throws<ScheduleOrderException>(builder.Build);
    Assert.Equal("Ring", exception.Group);
    Assert.Equal([typeof(Ring3), typeof(Ring1), typeof(Ring2), typeof(Ring3)], exception.Systems);
    Assert.Contains("Ring3 -> Ring1 -> Ring2 -> Ring3", exception.Message, StringComparison.Ordinal);
    Assert.DoesNotContain("AfterRing", exception.Message, StringComparison.Ordinal);
    Assert.Equal(0, probe.Prepared);
  }

  [Fact]
  public void A_system_that_names_itself_fails_even_alone_in_its_group() {
    var probe = new Probe();
    using var world = CreateRuntime().CreateWorld();
    var builder = world.Schedule().Group("Alone", group => group.Add(new Selfish(probe)));
    var exception = Assert.Throws<ScheduleOrderException>(builder.Build);
    Assert.Equal("Alone", exception.Group);
    Assert.Null(exception.OtherGroup);
    Assert.Equal([typeof(Selfish)], exception.Systems);
    Assert.Contains("Selfish", exception.Message, StringComparison.Ordinal);
    Assert.Contains("itself", exception.Message, StringComparison.Ordinal);
    Assert.Equal(0, probe.Prepared);
  }

  [Fact]
  public void Running_before_a_system_of_an_earlier_group_fails() {
    var probe = new Probe();
    using var world = CreateRuntime().CreateWorld();
    var builder = world.Schedule()
      .Group("Simulation", group => group.Add(new Anchor(probe)))
      .Group("Render", group => group.Add(new BeforeAnchor(probe)));
    var exception = Assert.Throws<ScheduleOrderException>(builder.Build);
    // The group of the system that declares, then the group of the system it names.
    Assert.Equal("Render", exception.Group);
    Assert.Equal("Simulation", exception.OtherGroup);
    Assert.Equal([typeof(BeforeAnchor), typeof(Anchor)], exception.Systems);
    Assert.Contains("BeforeAnchor", exception.Message, StringComparison.Ordinal);
    Assert.Contains("'Render'", exception.Message, StringComparison.Ordinal);
    Assert.Contains("'Simulation'", exception.Message, StringComparison.Ordinal);
    Assert.Equal(0, probe.Prepared);
  }

  [Fact]
  public void Running_after_a_system_of_a_later_group_fails() {
    var probe = new Probe();
    using var world = CreateRuntime().CreateWorld();
    var builder = world.Schedule()
      .Group("Simulation", group => group.Add(new AfterAnchor(probe)))
      .Group("Render", group => group.Add(new Anchor(probe)));
    var exception = Assert.Throws<ScheduleOrderException>(builder.Build);
    Assert.Equal("Simulation", exception.Group);
    Assert.Equal("Render", exception.OtherGroup);
    Assert.Equal([typeof(AfterAnchor), typeof(Anchor)], exception.Systems);
    Assert.Equal(0, probe.Prepared);
  }

  [Fact]
  public void A_target_in_the_same_group_does_not_excuse_one_in_a_group_on_the_wrong_side() {
    var probe = new Probe();
    using var world = CreateRuntime().CreateWorld();
    var builder = world.Schedule()
      .Group("Simulation", group => group.Add(new Anchor(probe)))
      .Group("Render", group => group.Add(new BeforeAnchor(probe)).Add(new Anchor(probe)));
    var exception = Assert.Throws<ScheduleOrderException>(builder.Build);
    Assert.Equal("Render", exception.Group);
    Assert.Equal("Simulation", exception.OtherGroup);
  }

  [Fact]
  public void Constraints_across_groups_that_their_order_satisfies_build() {
    var probe = new Probe();
    using var world = CreateRuntime().CreateWorld();
    using var schedule = world.Schedule()
      .Group("First", group => group.Add(new BeforeAnchor(probe)))
      .Group("Second", group => group.Add(new Anchor(probe)))
      .Group("Third", group => group.Add(new AfterAnchor(probe)))
      .Build();
    Assert.Equal(3, probe.Prepared);
    schedule.Run();
  }

  [Fact]
  public void A_builder_that_failed_fails_again_in_the_same_way_and_never_prepares_anything() {
    var probe = new Probe();
    using var world = CreateRuntime().CreateWorld();
    var builder = world.Schedule()
      .Group("Fine", group => group.Add(new Anchor(probe)).Add(new AfterAnchor(probe)))
      .Group("Loop", group => group.Add(new CycleB(probe)).Add(new CycleA(probe)));
    var first = Assert.Throws<ScheduleOrderException>(builder.Build);
    var second = Assert.Throws<ScheduleOrderException>(builder.Build);
    Assert.Equal(first.Message, second.Message);
    Assert.Equal([typeof(CycleB), typeof(CycleA), typeof(CycleB)], first.Systems);
    // Not even the systems of the group that could be ordered were prepared.
    Assert.Equal(0, probe.Prepared);
    Assert.Equal(0, world.GetStatistics().QueryPlanCount);
  }
}

// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Tests.Fixtures;
using static Roxy.Entities.Tests.Schedules.HandwrittenSystems;
using static Roxy.Entities.Tests.Schedules.OrderedSystems;

namespace Roxy.Entities.Tests.Schedules;

/// <summary>
///   Exercises the order a schedule gives the systems of a group from what the systems declare, with systems
///   written by hand.
/// </summary>
public sealed class ScheduleOrderTests {
  [Fact]
  public void Group_without_constraints_runs_in_the_order_of_Add() {
    var log = new OrderLog();
    using var world = CreateRuntime().CreateWorld();
    using var schedule = world.Schedule()
      .Group("Only", group => group.Add(new Loose2(log)).Add(new Alpha(log)).Add(new Loose1(log)))
      .Build();
    schedule.Run();
    Assert.Equal(["Loose2", "Alpha", "Loose1"], log.Entries);
  }

  [Fact]
  public void After_moves_a_system_behind_its_target_whatever_the_order_of_Add() {
    var log = new OrderLog();
    using var world = CreateRuntime().CreateWorld();
    using var schedule = world.Schedule()
      .Group("Only", group => group.Add(new Beta(log)).Add(new Alpha(log)))
      .Build();
    schedule.Run();
    Assert.Equal(["Alpha", "Beta"], log.Entries);
  }

  [Fact]
  public void Before_moves_a_system_ahead_of_its_target() {
    var log = new OrderLog();
    using var world = CreateRuntime().CreateWorld();
    using var schedule = world.Schedule()
      .Group("Only", group => group.Add(new Alpha(log)).Add(new Delta(log)))
      .Build();
    schedule.Run();
    Assert.Equal(["Delta", "Alpha"], log.Entries);
  }

  [Fact]
  public void A_relation_declared_from_both_sides_is_the_same_relation() {
    var log = new OrderLog();
    using var world = CreateRuntime().CreateWorld();
    using var schedule = world.Schedule()
      .Group("Only", group => group.Add(new Right(log)).Add(new Left(log)))
      .Build();
    schedule.Run();
    Assert.Equal(["Left", "Right"], log.Entries);
  }

  [Fact]
  public void A_chain_added_backwards_runs_forwards() {
    var log = new OrderLog();
    using var world = CreateRuntime().CreateWorld();
    using var schedule = world.Schedule()
      .Group("Only", group => group.Add(new Gamma(log)).Add(new Beta(log)).Add(new Alpha(log)).Add(new Delta(log)))
      .Build();
    schedule.Run();
    Assert.Equal(["Delta", "Alpha", "Beta", "Gamma"], log.Entries);
  }

  [Fact]
  public void Unrelated_systems_keep_the_order_of_Add_around_the_ones_that_moved() {
    var log = new OrderLog();
    using var world = CreateRuntime().CreateWorld();
    using var schedule = world.Schedule()
      .Group("Only", group => group
        .Add(new Loose1(log))
        .Add(new Gamma(log))
        .Add(new Loose2(log))
        .Add(new Beta(log))
        .Add(new Alpha(log)))
      .Build();
    schedule.Run();
    // Each step runs the ready system that was added first: the loose ones never wait, the chain waits for Alpha.
    Assert.Equal(["Loose1", "Loose2", "Alpha", "Beta", "Gamma"], log.Entries);
  }

  [Fact]
  public void Every_instance_of_a_type_obeys_and_instances_keep_their_own_order() {
    var log = new OrderLog();
    using var world = CreateRuntime().CreateWorld();
    using var schedule = world.Schedule()
      .Group("Only", group => group
        .Add(new Beta(log, "Beta1"))
        .Add(new Alpha(log, "Alpha1"))
        .Add(new Beta(log, "Beta2"))
        .Add(new Alpha(log, "Alpha2"))
        .Add(new Beta(log, "Beta3")))
      .Build();
    schedule.Run();
    Assert.Equal(["Alpha1", "Alpha2", "Beta1", "Beta2", "Beta3"], log.Entries);
  }

  [Fact]
  public void A_target_that_is_not_in_the_schedule_is_ignored() {
    var log = new OrderLog();
    using var world = CreateRuntime().CreateWorld();
    // Lonely names Missing, which is nowhere, and Alpha, which is not in this schedule either.
    using var schedule = world.Schedule()
      .Group("Only", group => group.Add(new Lonely(log)).Add(new Loose1(log)))
      .Build();
    schedule.Run();
    Assert.Equal(["Lonely", "Loose1"], log.Entries);
  }

  [Fact]
  public void A_constraint_across_groups_that_their_order_already_satisfies_changes_nothing() {
    var log = new OrderLog();
    using var world = CreateRuntime().CreateWorld();
    using var schedule = world.Schedule()
      .Group("First", group => group.Add(new Loose1(log)).Add(new Alpha(log)))
      // Beta runs after Alpha, which is in the group before: nothing to do, and nothing moves here.
      .Group("Second", group => group.Add(new Loose2(log)).Add(new Beta(log)))
      .Build();
    schedule.Run();
    Assert.Equal(["Loose1", "Alpha", "Loose2", "Beta"], log.Entries);
    log.Clear();
    schedule.Run("Second");
    Assert.Equal(["Loose2", "Beta"], log.Entries);
  }

  [Fact]
  public void The_order_is_asked_once_per_type_when_the_schedule_is_built_and_never_when_it_runs() {
    var log = new OrderLog();
    using var world = CreateRuntime().CreateWorld();
    var before = Lonely.Declarations;
    var builder = world.Schedule()
      .Group("First", group => group.Add(new Lonely(log)).Add(new Lonely(log)))
      .Group("Second", group => group.Add(new Lonely(log)));
    Assert.Equal(before, Lonely.Declarations);
    using var schedule = builder.Build();
    Assert.Equal(before + 1, Lonely.Declarations);
    schedule.Run();
    schedule.Run("Second");
    Assert.Equal(before + 1, Lonely.Declarations);
  }

  [Fact]
  public void Systems_that_declare_nothing_mix_with_systems_that_do() {
    var log = new OrderLog();
    using var world = CreateRuntime().CreateWorld();
    world.Add(world.Create(), new Health(0));
    // Heal implements the scheduling contract without the member that declares order.
    using var schedule = world.Schedule()
      .Group("Only", group => group.Add(new Beta(log)).Add<Heal>().Add(new Alpha(log)))
      .Build();
    schedule.Run();
    Assert.Equal(["Alpha", "Beta"], log.Entries);
    Assert.Equal(1, SumHealth(world));
  }

  [Fact]
  public void Running_a_reordered_schedule_allocates_nothing() {
    var log = new OrderLog();
    using var world = CreateRuntime().CreateWorld();
    using var schedule = world.Schedule()
      .Group("First", group => group.Add(new Gamma(log)).Add(new Beta(log)).Add(new Alpha(log)))
      .Group("Second", group => group.Add(new Right(log)).Add(new Left(log)))
      .Build();
    for (var iteration = 0; iteration < 128; iteration++) {
      schedule.Run();
      schedule.Run("Second");
    }

    var before = AllocationMeasurement.Start();
    for (var iteration = 0; iteration < 1000; iteration++) {
      schedule.Run();
      schedule.Run("Second");
    }

    var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
    Assert.Equal(0L, allocated);
    log.Clear();
    schedule.Run();
    Assert.Equal(["Alpha", "Beta", "Gamma", "Left", "Right"], log.Entries);
  }

  private static int SumHealth(World world) {
    var sum = 0;
    var query = world.Query().Read<Health>().Prepare();
    using var scope = query.Read();
    foreach (var chunk in scope) {
      foreach (var health in chunk.Read<Health>()) sum += health.Value;
    }

    return sum;
  }
}

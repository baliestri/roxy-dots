// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using static Roxy.Entities.Tests.Schedules.AccessSystems;

namespace Roxy.Entities.Tests.Schedules;

/// <summary>
///   Exercises how a concurrent group is split into batches: consecutive systems that neither conflict nor are
///   ordered against each other share a batch, and anything else starts a new one.
/// </summary>
public sealed class ScheduleBatchTests {
  [Fact]
  public void Reads_of_the_same_component_share_a_batch() {
    var batches = Batches(static group => group.RunConcurrently().Add<ReadsPosition>().Add<AlsoReadsPosition>());
    Assert.Equal([[typeof(ReadsPosition), typeof(AlsoReadsPosition)]], batches);
  }

  [Fact]
  public void A_write_starts_a_new_batch_when_the_batch_touches_its_component() {
    var batches = Batches(static group => group.RunConcurrently()
      .Add<ReadsPosition>().Add<WritesVelocity>().Add<WritesPosition>().Add<WritesHealth>());
    // WritesVelocity reads Health, so WritesHealth cannot join the batch it is in, but it can join the next.
    Assert.Equal([
      [typeof(ReadsPosition), typeof(WritesVelocity)],
      [typeof(WritesPosition), typeof(WritesHealth)]
    ], batches);
  }

  [Fact]
  public void Resources_split_batches_like_components() {
    var batches = Batches(static group => group.RunConcurrently()
      .Add<ReadsGravity>().Add<AlsoReadsGravity>().Add<WritesWind>().Add<WritesGravity>());
    Assert.Equal([
      [typeof(ReadsGravity), typeof(AlsoReadsGravity), typeof(WritesWind)],
      [typeof(WritesGravity)]
    ], batches);
  }

  [Fact]
  public void A_system_that_declares_nothing_runs_alone() {
    var batches = Batches(static group => group.RunConcurrently()
      .Add<ReadsPosition>().Add<Undeclared>().Add<AlsoReadsPosition>().Add<Undeclared>());
    Assert.Equal([
      [typeof(ReadsPosition)], [typeof(Undeclared)], [typeof(AlsoReadsPosition)], [typeof(Undeclared)]
    ], batches);
  }

  [Fact]
  public void A_declared_order_starts_a_new_batch_even_without_a_conflict() {
    var after = Batches(static group => group.RunConcurrently().Add<ReadsPosition>().Add<AfterReader>());
    Assert.Equal([[typeof(ReadsPosition)], [typeof(AfterReader)]], after);
    // Declared from the other side, after the group was sorted.
    var before = Batches(static group => group.RunConcurrently().Add<ReadsPosition>().Add<BeforeReader>());
    Assert.Equal([[typeof(BeforeReader)], [typeof(ReadsPosition)]], before);
  }

  [Fact]
  public void The_same_system_added_twice_shares_a_batch_only_when_it_writes_nothing() {
    var readers = Batches(static group => group.RunConcurrently().Add<ReadsPosition>().Add<ReadsPosition>());
    Assert.Equal([[typeof(ReadsPosition), typeof(ReadsPosition)]], readers);
    var writers = Batches(static group => group.RunConcurrently().Add<WritesPosition>().Add<WritesPosition>());
    Assert.Equal([[typeof(WritesPosition)], [typeof(WritesPosition)]], writers);
  }

  [Fact]
  public void A_group_that_does_not_ask_is_not_split_and_its_access_is_never_asked_for() {
    var before = Counted.Declarations;
    var batches = Batches(static group => group.Add<ReadsPosition>().Add<AlsoReadsPosition>().Add<Counted>());
    Assert.Equal([[typeof(ReadsPosition)], [typeof(AlsoReadsPosition)], [typeof(Counted)]], batches);
    Assert.Equal(before, Counted.Declarations);
  }

  [Fact]
  public void Asking_twice_is_asking_once() {
    var batches = Batches(static group => group.RunConcurrently().RunConcurrently()
      .Add<ReadsPosition>().Add<AlsoReadsPosition>());
    Assert.Single(batches);
  }

  [Fact]
  public void Access_is_asked_for_once_per_type_and_per_build() {
    using var world = CreateRuntime().CreateWorld();
    var builder = world.Schedule()
      .Group("First", static group => group.RunConcurrently().Add<Counted>().Add<Counted>())
      .Group("Second", static group => group.RunConcurrently().Add<Counted>());
    var before = Counted.Declarations;
    builder.Plan();
    Assert.Equal(before + 1, Counted.Declarations);
    builder.Plan();
    Assert.Equal(before + 2, Counted.Declarations);
  }

  [Fact]
  public void A_group_that_runs_concurrently_still_builds_and_runs() {
    using var world = CreateRuntime().CreateWorld();
    using var schedule = world.Schedule()
      .Group("Only", static group => group.RunConcurrently().Add<ReadsPosition>().Add<WritesPosition>())
      .Build();
    schedule.Run();
  }

  private static Type[][] Batches(Action<ScheduleGroupBuilder> configure) {
    using var world = CreateRuntime().CreateWorld();
    var plan = Assert.Single(world.Schedule().Group("Only", configure).Plan());
    var batches = new Type[plan.Batches.Length][];
    var start = 0;
    for (var index = 0; index < batches.Length; index++) {
      batches[index] = [.. plan.Entries.GetRange(start, plan.Batches[index]).Select(static entry => entry.System)];
      start += plan.Batches[index];
    }

    return batches;
  }
}

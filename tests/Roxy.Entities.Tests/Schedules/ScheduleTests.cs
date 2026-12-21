// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using Roxy.Entities.Tests.Fixtures;
using static Roxy.Entities.Tests.Schedules.HandwrittenSystems;

namespace Roxy.Entities.Tests.Schedules;

/// <summary>Exercises building and running a schedule with systems written by hand.</summary>
public sealed class ScheduleTests {
  [Fact]
  public void Systems_run_in_group_order_and_groups_in_schedule_order() {
    var log = new List<string>();
    using var world = CreateRuntime().CreateWorld();
    using var schedule = world.Schedule()
      .Group("First", group => group.Add(Log(log, "a")).Add(Log(log, "b")))
      .Group("Second", group => group.Add(Log(log, "c")).Add(Log(log, "a")))
      .Build();
    schedule.Run();
    Assert.Equal(["a", "b", "c", "a"], log);
    log.Clear();
    schedule.Run("Second");
    Assert.Equal(["c", "a"], log);
    schedule.Run("First");
    Assert.Equal(["c", "a", "a", "b"], log);
  }

  [Fact]
  public void Commands_of_a_group_are_played_back_when_it_ends_and_seen_by_the_next_group() {
    using var world = CreateRuntime().CreateWorld();
    var seenInsideGroup = -1L;
    using var schedule = world.Schedule()
      .Group("Spawn", group => group
        .Add(Spawn(1))
        // Nothing exists yet inside the group that recorded the creation.
        .Add(new Step((current, _) => seenInsideGroup = current.EntityCount)))
      .Group("Heal", group => group.Add(new Heal(4)))
      .Build();
    schedule.Run();
    Assert.Equal(0, seenInsideGroup);
    Assert.Equal(1u, world.EntityCount);
    // The next group already sees the spawned entity: 1 + (4 + 1).
    Assert.Equal(6, SumHealth(world));
  }

  [Fact]
  public void Systems_of_one_group_share_its_buffer_and_other_groups_get_their_own() {
    var buffers = new List<CommandBuffer>();
    using var world = CreateRuntime().CreateWorld();
    using var schedule = world.Schedule()
      .Group("A", group => group.Add(Capture(buffers)).Add(Capture(buffers)))
      .Group("B", group => group.Add(Capture(buffers)))
      .Build();
    schedule.Run();
    Assert.Same(buffers[0], buffers[1]);
    Assert.NotSame(buffers[0], buffers[2]);
    Assert.All(buffers, static buffer => Assert.Equal(CommandBufferState.Recording, buffer.State));
  }

  [Fact]
  public void Group_without_commands_plays_nothing_back() {
    using var world = CreateRuntime().CreateWorld();
    world.Add(world.Create(), new Health(1));
    using var schedule = world.Schedule().Group("Heal", group => group.Add<Heal>()).Build();
    schedule.Run();
    Assert.Equal(2, SumHealth(world));
    Assert.Equal(0, world.GetStatistics().CommandsRecorded);
    Assert.Equal(0, world.GetStatistics().CommandsExecuted);
  }

  [Fact]
  public void Same_system_type_can_be_added_twice_with_and_without_a_configured_value() {
    using var world = CreateRuntime().CreateWorld();
    world.Add(world.Create(), new Health(0));
    using var schedule = world.Schedule()
      .Group("Heal", group => group.Add<Heal>().Add(new Heal(9)).Add<Heal>())
      .Build();
    schedule.Run();
    // The default value adds one, the configured one adds ten.
    Assert.Equal(12, SumHealth(world));
  }

  [Fact]
  public void Configured_value_is_copied_when_it_is_added() {
    using var world = CreateRuntime().CreateWorld();
    world.Add(world.Create(), new Health(0));
    Heal[] configured = [new(2)];
    var builder = world.Schedule().Group("Heal", group => group.Add(in configured[0]));
    // Changing the source after it was added must not reach the schedule.
    configured[0] = new Heal(100);
    using var schedule = builder.Build();
    schedule.Run();
    Assert.Equal(3, SumHealth(world));
  }

  [Fact]
  public void Empty_schedule_and_empty_group_do_nothing() {
    using var world = CreateRuntime().CreateWorld();
    using var empty = world.Schedule().Build();
    empty.Run();
    using var schedule = world.Schedule().Group("Empty", static _ => { }).Build();
    schedule.Run();
    schedule.Run("Empty");
    Assert.Equal(0u, world.EntityCount);
  }

  [Fact]
  public void Group_names_must_be_present_and_unique() {
    using var world = CreateRuntime().CreateWorld();
    var builder = world.Schedule().Group("A", static _ => { });
    Assert.Throws<ArgumentException>(() => builder.Group("A", static _ => { }));
    Assert.Throws<ArgumentException>(() => builder.Group(string.Empty, static _ => { }));
    Assert.Throws<ArgumentNullException>(() => builder.Group(null!, static _ => { }));
    Assert.Throws<ArgumentNullException>(() => builder.Group("B", null!));
    // Names are compared ordinally, and a rejected group leaves the builder usable.
    using var schedule = builder.Group("a", static _ => { }).Build();
    schedule.Run("A");
    schedule.Run("a");
  }

  [Fact]
  public void Running_an_unknown_group_is_rejected() {
    using var world = CreateRuntime().CreateWorld();
    using var schedule = world.Schedule().Group("A", static _ => { }).Build();
    Assert.Throws<ArgumentException>(() => schedule.Run("B"));
    Assert.Throws<ArgumentNullException>(() => schedule.Run(null!));
  }

  [Fact]
  public void A_World_can_have_several_schedules() {
    using var world = CreateRuntime().CreateWorld();
    world.Add(world.Create(), new Health(0));
    using var first = world.Schedule().Group("Heal", group => group.Add<Heal>()).Build();
    using var second = world.Schedule().Group("Heal", group => group.Add(new Heal(1))).Build();
    first.Run();
    second.Run();
    first.Run();
    Assert.Equal(4, SumHealth(world));
  }

  [Fact]
  public void Running_requires_no_active_access_even_for_an_empty_group() {
    var log = new List<string>();
    using var world = CreateRuntime().CreateWorld();
    using var schedule = world.Schedule()
      .Group("Empty", static _ => { })
      .Group("Log", group => group.Add(Log(log, "ran")))
      .Build();
    using (world.Read()) {
      Assert.Throws<InvalidOperationException>(schedule.Run);
      Assert.Throws<InvalidOperationException>(() => schedule.Run("Empty"));
    }

    using (world.Write()) {
      Assert.Throws<InvalidOperationException>(() => schedule.Run("Log"));
    }

    Assert.Empty(log);
    schedule.Run();
    Assert.Equal(["ran"], log);
  }

  [Fact]
  public void Running_from_inside_a_system_is_rejected() {
    using var world = CreateRuntime().CreateWorld();
    var inner = new Schedule?[1];
    using var schedule = world.Schedule()
      .Group("Outer", group => group.Add(new Step((current, _) =>
      {
        using var scope = current.Read();
        inner[0]!.Run();
      })))
      .Build();
    inner[0] = schedule;
    Assert.Throws<InvalidOperationException>(schedule.Run);
    // Access was released on the way out.
    world.Destroy(world.Create());
  }

  [Fact]
  [SuppressMessage("ReSharper", "DisposeOnUsingVariable",
    Justification = "Disposal is exercised early and repeatedly on purpose; using keeps cleanup if an assert fails.")]
  public void Disposed_schedule_is_rejected_and_disposal_is_idempotent() {
    using var world = CreateRuntime().CreateWorld();
    using var schedule = world.Schedule().Group("A", static _ => { }).Build();
    schedule.Dispose();
    schedule.Dispose();
    Assert.Throws<ObjectDisposedException>(schedule.Run);
    Assert.Throws<ObjectDisposedException>(() => schedule.Run("A"));
  }

  [Fact]
  [SuppressMessage("ReSharper", "DisposeOnUsingVariable",
    Justification = "The World is disposed early to check the schedule afterwards; using keeps cleanup on failure.")]
  public void Schedule_of_a_disposed_World_is_rejected_and_can_still_be_disposed() {
    using var world = CreateRuntime().CreateWorld();
    var schedule = world.Schedule().Group("Heal", group => group.Add<Heal>()).Build();
    world.Dispose();
    Assert.Throws<ObjectDisposedException>(schedule.Run);
    schedule.Dispose();
    Assert.Throws<ObjectDisposedException>(world.Schedule);
  }

  [Fact]
  public void Failed_preparation_creates_no_schedule() {
    using var world = CreateRuntime().CreateWorld();
    var builder = world.Schedule()
      .Group("A", group => group.Add<Heal>())
      .Group("B", group => group.Add<Unpreparable>());
    Assert.Throws<InvalidOperationException>(builder.Build);
    // Nothing of the failed attempt holds access or changed the World.
    world.Destroy(world.Create());
    Assert.Equal(0u, world.EntityCount);
  }

  [Fact]
  public void Warm_schedule_with_set_playback_allocates_nothing() {
    using var world = CreateRuntime().CreateWorld();
    var entity = world.Create();
    world.Add(entity, new Health(0));
    var value = new Health(3);
    using var schedule = world.Schedule()
      .Group("Update", group => group
        .Add<Heal>()
        .Add(new Step((_, commands) => commands.Set(entity, in value))))
      .Group("After", group => group.Add<Heal>())
      .Build();
    for (var iteration = 0; iteration < 128; iteration++) schedule.Run();
    var before = AllocationMeasurement.Start();
    for (var iteration = 0; iteration < 1000; iteration++) schedule.Run();
    var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
    Assert.Equal(0L, allocated);
    // Every run ends with the Set value plus the heal of the next group.
    Assert.Equal(4, SumHealth(world));
  }

  private static Step Log(List<string> log, string name)
    => new((_, _) => log.Add(name));

  private static Step Capture(List<CommandBuffer> buffers)
    => new((_, commands) => buffers.Add(commands));

  private static Step Spawn(int health)
    => new((_, commands) => commands.Add(commands.Create(), new Health(health)));

  private static long SumHealth(World world) {
    long sum = 0;
    using var scope = world.Query().Read<Health>().Prepare().Read();
    foreach (var chunk in scope) {
      foreach (var health in chunk.Read<Health>()) sum += health.Value;
    }

    return sum;
  }
}

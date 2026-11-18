// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Roxy.Entities.Tests.Fixtures;
using static Roxy.Entities.Tests.Schedules.ConcurrentSystems;

namespace Roxy.Entities.Tests.Schedules;

/// <summary>
///   Exercises a concurrent group that runs: the systems of a batch run at the same time, and the World ends as it
///   ends when the same group runs in sequence.
/// </summary>
public sealed class ConcurrentScheduleTests {
  private const int WORKERS = 3;
  private const int MANY = 6000;

  public static TheoryData<int> Modes => [WORKERS, 0, -1];

  [Theory]
  [MemberData(nameof(Modes))]
  public void A_concurrent_group_leaves_the_World_the_same_group_in_sequence_leaves(int workers) {
    for (var round = 0; round < 20; round++) {
      using var pool = workers < 0 ? null : new WorkerPool(workers);
      var (sequential, sequentialRecorded) = RunOnce(pool, false);
      var (concurrent, concurrentRecorded) = RunOnce(pool, true);
      Assert.Equal(sequential, concurrent);
      // Each command is counted once.
      Assert.Equal(sequentialRecorded, concurrentRecorded);
    }
  }

  [Fact]
  public void The_systems_of_a_batch_run_at_the_same_time() {
    using var pool = new WorkerPool(WORKERS);
    using var world = Populate(pool);
    var probe = new Probe { Wait = true };
    using var schedule = world.Schedule()
      .Group("Only", group => group.RunConcurrently().Add(new Move(probe)).Add(new Heal(probe)))
      .Build();

    schedule.Run();

    Assert.Equal(2, probe.Started);
    Assert.Equal(0, probe.MissedRendezvous);
  }

  [Fact]
  public void A_failure_lets_the_batch_finish_stops_the_group_and_discards_its_commands() {
    using var pool = new WorkerPool(WORKERS);
    using var world = Populate(pool);
    var probe = new Probe { Trip = 10 };
    var entities = world.EntityCount;
    using var schedule = world.Schedule()
      .Group("Only", group => group.RunConcurrently()
        .Add(new Move(probe)).Add(new Heal(probe)).Add(new Census(probe)).Add(new Drift(probe)))
      .Build();

    var thrown = Assert.Throws<InvalidOperationException>(schedule.Run);

    Assert.Equal("Tripped.", thrown.Message);
    // Every system of the first batch ran, however the threads went; the batch with Drift never started.
    Assert.Equal(3, probe.Started);
    // The commands of the group were discarded: nothing was created or destroyed.
    Assert.Equal(entities, world.EntityCount);
    // The schedule and the World stay usable.
    world.Add(world.Create(), new Health(1));
  }

  [Fact]
  public void When_several_systems_fail_the_one_first_in_the_group_is_thrown() {
    using var pool = new WorkerPool(WORKERS);
    using var world = Populate(pool);
    var probe = new Probe { Trip = 10 };
    using var schedule = world.Schedule()
      .Group("Only", group => group.RunConcurrently().Add(new Census(probe)).Add(new Heal(probe)).Add(new Liar(probe))
        .Add(new Move(probe)))
      .Build();

    // Liar and Move both write positions: whichever acquires second is refused. Heal comes before both and
    // throws its own exception, which is the one that reaches the caller.
    var thrown = Assert.Throws<InvalidOperationException>(schedule.Run);
    Assert.Equal("Tripped.", thrown.Message);
  }

  [Fact]
  [SuppressMessage("ReSharper", "AccessToDisposedClosure",
    Justification = "The group is configured while the schedule is built, before the handshake is disposed.")]
  public void A_system_that_touches_more_than_it_declares_is_refused() {
    using var pool = new WorkerPool(WORKERS);
    using var world = Populate(pool);
    using var handshake = new Handshake();
    using var schedule = world.Schedule()
      .Group("Only", group => group.RunConcurrently().Add(new Holder(handshake)).Add(new Taker(handshake)))
      .Build();

    var thrown = Assert.Throws<InvalidOperationException>(schedule.Run);

    Assert.Contains("'Position'", thrown.Message, StringComparison.Ordinal);
    // Nothing was left held.
    world.Add(world.Create(), new Health(1));
  }

  [Fact]
  public void A_creation_in_a_batch_of_several_systems_is_no_target_in_a_later_run() {
    using var pool = new WorkerPool(WORKERS);
    using var world = Populate(pool);
    var probe = new Probe();
    using var schedule = world.Schedule()
      .Group("Only", group => group.RunConcurrently().Add(new Keeper(probe)).Add(new Census(new Probe())))
      .Build();
    schedule.Run();

    var thrown = Assert.Throws<InvalidOperationException>(schedule.Run);

    Assert.Contains("parallel run", thrown.Message, StringComparison.Ordinal);
  }

  [Fact]
  public void A_system_alone_in_its_batch_records_straight_into_the_buffer_of_its_group() {
    using var pool = new WorkerPool(WORKERS);
    using var world = Populate(pool);
    var probe = new Probe();
    using var schedule = world.Schedule()
      .Group("Only", group => group.RunConcurrently().Add(new Keeper(probe)))
      .Build();
    schedule.Run();

    // Its creation belonged to the buffer of the group, which started over: refused like any stale one.
    var thrown = Assert.Throws<InvalidOperationException>(schedule.Run);

    Assert.DoesNotContain("parallel run", thrown.Message, StringComparison.Ordinal);
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void A_warmed_up_concurrent_group_does_not_allocate_on_the_calling_thread(bool withWorkers) {
    using var pool = new WorkerPool(WORKERS);
    using var world = Populate(withWorkers ? pool : null);
    using var schedule = world.Schedule()
      // Two systems of one batch that record nothing, so no playback runs.
      .Group("Only", static group => group.RunConcurrently().Add(new Census(null!)).Add(new Liar(null!)))
      .Build();
    for (var round = 0; round < 3; round++) schedule.Run();

    var before = AllocationMeasurement.Start();
    for (var round = 0; round < 10; round++) schedule.Run();
    Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
  }

  private static (List<(int Health, float X)> State, long Recorded) RunOnce(WorkerPool? pool, bool concurrent) {
    using var world = Populate(pool);
    using var schedule = world.Schedule()
      .Group("Simulation", group =>
      {
        if (concurrent) {
          group.RunConcurrently();
        }

        group.Add(new Move(null!)).Add(new Heal(null!)).Add(new Census(null!)).Add(new Drift(null!));
      })
      .Build();
    schedule.Run();
    schedule.Run();
    return (State(world), world.GetStatistics().CommandsRecorded);
  }

  private static World Populate(WorkerPool? pool) {
    var builder = new RuntimeBuilder()
      .RegisterComponent<Position>(nameof(Position))
      .RegisterComponent<Velocity>(nameof(Velocity))
      .RegisterComponent<Health>(nameof(Health))
      .RegisterComponent<Constructed>(nameof(Constructed));
    var world = (pool is null ? builder : builder.UseWorkers(pool)).Build().CreateWorld();
    world.SetResource(new Tally());
    for (var index = 0; index < MANY; index++) {
      var entity = world.Create();
      world.Add(entity, new Position(new Vector3(index, 0, 0)));
      world.Add(entity, new Velocity(Vector3.One));
      world.Add(entity, new Health(index));
      if (index % 4 == 0) {
        world.Add(entity, new Constructed());
      }
    }

    return world;
  }

  // Entities created by playback have no handle here, so the World is compared in the order its chunks hold
  // rows, which depends on the order the commands were applied in.
  private static List<(int Health, float X)> State(World world) {
    var values = new List<(int Health, float X)>();
    var query = world.Query().Read<Health>().OptionalRead<Position>().Prepare();
    using var scope = query.Read();
    foreach (var chunk in scope) {
      var health = chunk.Read<Health>();
      var hasPosition = chunk.TryRead<Position>(out var positions);
      for (var row = 0; row < health.Length; row++)
        values.Add((health[row].Value, hasPosition ? positions[row].Value.X : float.NaN));
    }

    using var read = world.Read();
    var tally = read.Resource<Tally>();
    values.Add(((int)tally.Rows, tally.Sum));
    return values;
  }
}

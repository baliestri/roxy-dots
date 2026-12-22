// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Roxy.Entities.Tests.Fixtures;

namespace Roxy.Entities.Tests.Access;

/// <summary>
///   Exercises the batch mode of a World: acquisitions that touch different data may be held at the same time,
///   from different threads, and one that conflicts with an active acquisition is refused and leaves nothing
///   behind. Outside a batch nothing changes.
/// </summary>
[SuppressMessage("ReSharper", "AccessToDisposedClosure",
  Justification = "Threads are joined before anything they capture is disposed.")]
public sealed class AccessBatchTests {
  private const int SLOTS = 16;
  private readonly static TimeSpan _limit = TimeSpan.FromSeconds(30);

  [Fact]
  public void Reads_of_the_same_component_are_held_together() {
    using var world = CreateWorld();
    var first = world.Query().Read<Position>().Prepare();
    var second = world.Query().Read<Position>().Read<Velocity>().Prepare();
    using var batch = world.OpenBatch(SLOTS);
    using var a = first.Read();
    using var b = second.Read();
    Assert.Equal(1, Count(a));
    Assert.Equal(1, Count(b));
  }

  [Fact]
  public void Writes_of_different_components_are_held_together() {
    using var world = CreateWorld();
    var positions = world.Query().Write<Position>().Prepare();
    var velocities = world.Query().Write<Velocity>().Prepare();
    using var batch = world.OpenBatch(SLOTS);
    using var a = positions.Write();
    using var b = velocities.Write();
    foreach (var chunk in a) chunk.Write<Position>()[0].Value = Vector3.One;
    foreach (var chunk in b) chunk.Write<Velocity>()[0].Value = Vector3.One;
  }

  [Theory]
  [InlineData(true, true)]
  [InlineData(true, false)]
  [InlineData(false, true)]
  public void A_write_and_any_other_access_to_the_same_component_conflict(bool firstWrites, bool secondWrites) {
    using var world = CreateWorld();
    var first = Prepare(world, firstWrites);
    var second = Prepare(world, secondWrites);
    using (world.OpenBatch(SLOTS)) {
      if (firstWrites) {
        using var held = first.Write();
        AssertRefused(second, secondWrites, nameof(Position));
      }
      else {
        using var held = first.Read();
        AssertRefused(second, secondWrites, nameof(Position));
      }
    }

    // The refused acquisition left nothing behind: the batch closed, and the World takes a structural change.
    world.Add(world.Create(), new Health(1));
  }

  [Fact]
  public void A_change_filter_counts_as_a_read_of_its_component() {
    using var world = CreateWorld();
    var watcher = world.Query().Read<Velocity>().Changed<Position>().Prepare();
    var writer = world.Query().Write<Position>().Prepare();
    using var batch = world.OpenBatch(SLOTS);
    using var held = watcher.Read();
    Assert.Throws<InvalidOperationException>(() => writer.Write().Dispose());
  }

  [Fact]
  public void Resources_conflict_like_components() {
    using var world = CreateWorld();
    world.SetResource(new Gravity { Value = 1 });
    world.SetResource(new Wind { Value = 2 });
    var positions = world.Query().Write<Position>().Prepare();
    var velocities = world.Query().Write<Velocity>().Prepare();
    var healths = world.Query().Read<Health>().Prepare();
    using var batch = world.OpenBatch(SLOTS);
    using var a = positions.Write();
    using var b = velocities.Write();
    using var c = healths.Read();
    // Two reads of one resource, and writes of two different ones, are fine. A write scope reads a resource
    // through ReadResource; Resource would count as a write.
    Assert.Equal(1, a.ReadResource<Gravity>().Value);
    Assert.Equal(1, c.Resource<Gravity>().Value);
    b.Resource<Wind>().Value = 3;
    // Writing a resource another acquisition reads is not. A scope cannot be captured by a lambda.
    try {
      b.Resource<Gravity>().Value = 4;
      Assert.Fail("A resource another acquisition reads was handed out for writing.");
    }
    catch (InvalidOperationException exception) {
      Assert.Contains(nameof(Gravity), exception.Message, StringComparison.Ordinal);
    }

    // Asking again for what an acquisition already holds is fine.
    a.ReadResource<Gravity>();
    Assert.Equal(3, b.Resource<Wind>().Value);
  }

  [Fact]
  public void A_scope_of_the_whole_World_declares_nothing_and_so_conflicts_unless_everything_only_reads() {
    using var world = CreateWorld();
    var reading = world.Query().Read<Position>().Prepare();
    var writing = world.Query().Write<Velocity>().Prepare();
    using (world.OpenBatch(SLOTS)) {
      using var read = world.Read();
      using var query = reading.Read();
      using var other = world.Read();
      Assert.Throws<InvalidOperationException>(() => writing.Write().Dispose());
      Assert.Throws<InvalidOperationException>(() => world.Write().Dispose());
    }

    using (world.OpenBatch(SLOTS)) {
      using var write = world.Write();
      Assert.Throws<InvalidOperationException>(() => reading.Read().Dispose());
    }
  }

  [Fact]
  public void No_structural_change_starts_while_a_batch_is_open() {
    using var world = CreateWorld();
    using (world.OpenBatch(SLOTS)) {
      Assert.Throws<InvalidOperationException>(() => world.Create());
      Assert.Throws<InvalidOperationException>(() => world.Query().Read<Health>().Prepare());
    }

    world.Create();
  }

  [Fact]
  public void A_batch_opens_and_closes_only_when_nothing_is_held() {
    using var world = CreateWorld();
    var query = world.Query().Read<Position>().Prepare();
    using (query.Read()) {
      Assert.Throws<InvalidOperationException>(() => world.OpenBatch(SLOTS));
    }

    var batch = world.OpenBatch(SLOTS);
    Assert.Throws<InvalidOperationException>(() => world.OpenBatch(SLOTS));
    var held = query.Read();
    Assert.Throws<InvalidOperationException>(batch.Dispose);
    held.Dispose();
    batch.Dispose();
    // Closing twice does nothing.
    batch.Dispose();
  }

  [Fact]
  public void A_batch_never_grows_and_refuses_an_acquisition_once_its_room_is_used_up() {
    using var world = CreateWorld();
    var query = world.Query().Read<Position>().Prepare();
    using var batch = world.OpenBatch(2);
    // The room is at least what was asked for. Reads of the same query never conflict, so only room refuses.
    var held = 0;
    var refused = HoldUntilRefused(query, ref held);
    Assert.True(held >= 2);
    Assert.Contains("no room", refused.Message, StringComparison.Ordinal);
  }

  [Fact]
  public void Writers_held_together_each_stamp_their_own_version() {
    using var world = CreateWorld();
    var self = world.Query().Write<Position>().Changed<Position>().Prepare();
    var other = world.Query().Write<Velocity>().Prepare();
    // First traversal sees everything.
    using (var scope = self.Write()) {
      foreach (var chunk in scope) chunk.Write<Position>();
    }

    using (world.OpenBatch(SLOTS)) {
      using var mine = self.Write();
      // A writer acquired after this one moves the version of the World past the one this one carries.
      using var theirs = other.Write();
      foreach (var chunk in theirs) chunk.Write<Velocity>();
      foreach (var chunk in mine) chunk.Write<Position>();
    }

    // What the query wrote carries its own version, which it remembers: it does not see it again.
    using (var scope = self.Write()) {
      foreach (var chunk in scope) Assert.Fail($"A chunk of {chunk.Count} rows was seen by the query that wrote it.");
    }
  }

  [Fact]
  public void Checking_a_held_acquisition_during_a_batch_does_not_allocate() {
    using var world = CreateWorld();
    world.SetResource(new Gravity { Value = 1 });
    var query = world.Query().Write<Position>().Prepare();
    using var batch = world.OpenBatch(SLOTS);
    using var scope = query.Write();
    Touch(scope);
    var before = AllocationMeasurement.Start();
    for (var round = 0; round < 100; round++) Touch(scope);
    Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
  }

  [Fact]
  public void Threads_that_touch_different_components_are_never_refused() {
    using var world = CreateWorld();
    PreparedQuery[] queries = [
      world.Query().Write<Position>().Prepare(), world.Query().Write<Velocity>().Prepare(),
      world.Query().Write<Health>().Prepare(), world.Query().Write<Constructed>().Prepare()
    ];
    var refused = 0;
    using (world.OpenBatch(SLOTS)) {
      RunTogether(queries.Length, index =>
      {
        for (var round = 0; round < 10_000; round++)
          try {
            using var scope = queries[index].Write();
          }
          catch (InvalidOperationException) {
            Interlocked.Increment(ref refused);
          }
      });
    }

    Assert.Equal(0, refused);
  }

  [Fact]
  public void Threads_that_write_the_same_component_never_hold_it_together() {
    using var world = CreateWorld();
    var first = world.Query().Write<Position>().Prepare();
    var second = world.Query().Write<Position>().Read<Velocity>().Prepare();
    var holders = 0;
    var overlapped = 0;
    var held = 0;
    using (world.OpenBatch(SLOTS)) {
      RunTogether(2, index =>
      {
        var query = index == 0 ? first : second;
        for (var round = 0; round < 10_000; round++)
          try {
            using var scope = query.Write();
            if (Interlocked.Increment(ref holders) > 1) {
              Interlocked.Increment(ref overlapped);
            }

            Interlocked.Increment(ref held);
            Interlocked.Decrement(ref holders);
          }
          catch (InvalidOperationException) {
            // Refused while the other thread held it: expected.
          }
      });
    }

    Assert.Equal(0, overlapped);
    Assert.True(held > 0);
  }

  // Each level holds one more read until the batch refuses one; the scopes are released as the calls return.
  private static InvalidOperationException HoldUntilRefused(PreparedQuery query, ref int held) {
    QueryReadScope scope;
    try {
      scope = query.Read();
    }
    catch (InvalidOperationException exception) {
      return exception;
    }

    using (scope) {
      held++;
      return HoldUntilRefused(query, ref held);
    }
  }

  private static void Touch(QueryWriteScope scope) {
    foreach (var chunk in scope) _ = chunk.Write<Position>();
    _ = scope.Resource<Gravity>();
  }

  private static void RunTogether(int threads, Action<int> body) {
    using var start = new Barrier(threads);
    var workers = new Thread[threads];
    Exception? failure = null;
    for (var index = 0; index < threads; index++) {
      var value = index;
      workers[index] = new Thread(() =>
      {
        try {
          start.SignalAndWait(_limit);
          body(value);
        }
        catch (Exception exception) {
          Interlocked.CompareExchange(ref failure, exception, null);
        }
      });
      workers[index].Start();
    }

    foreach (var worker in workers) Assert.True(worker.Join(_limit));
    Assert.Null(failure);
  }

  // Which slot an acquisition gets depends on which thread acquires first. A resource claimed through a slot
  // that never claimed one before must not allocate: here the second acquisition claims, where in the warm-up
  // only the first one did.
  [Fact]
  public void A_resource_claimed_through_a_slot_never_used_for_one_allocates_nothing() {
    using var world = CreateWorld();
    world.SetResource(new Wind { Value = 2 });
    var positions = world.Query().Write<Position>().Prepare();
    var velocities = world.Query().Write<Velocity>().Prepare();
    ClaimThroughOneOf(world, positions, velocities, false);

    var before = AllocationMeasurement.Start();
    ClaimThroughOneOf(world, positions, velocities, true);
    var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

    Assert.Equal(0L, allocated);
  }

  private static void ClaimThroughOneOf(World world, PreparedQuery first, PreparedQuery second, bool claimInSecond) {
    using var batch = world.OpenBatch(SLOTS);
    using var a = first.Write();
    using var b = second.Write();
    if (claimInSecond) {
      b.Resource<Wind>().Value++;
    }
    else {
      a.Resource<Wind>().Value++;
    }
  }

  private static World CreateWorld() {
    var world = CreateRuntime().CreateWorld();
    var entity = world.Create();
    world.Add(entity, new Position(Vector3.Zero));
    world.Add(entity, new Velocity(Vector3.Zero));
    world.Add(entity, new Health(1));
    world.Add(entity, new Constructed());
    return world;
  }

  private static PreparedQuery Prepare(World world, bool writes)
    => writes ? world.Query().Write<Position>().Prepare() : world.Query().Read<Position>().Prepare();

  private static void AssertRefused(PreparedQuery query, bool writes, string name) {
    var thrown = Assert.Throws<InvalidOperationException>(() =>
    {
      if (writes) {
        using var scope = query.Write();
      }
      else {
        using var scope = query.Read();
      }
    });
    Assert.Contains(name, thrown.Message, StringComparison.Ordinal);
  }

  private static int Count(QueryReadScope scope) {
    var count = 0;
    foreach (var chunk in scope) count += chunk.Count;
    return count;
  }

  private struct Gravity {
    public int Value;
  }

  private struct Wind {
    public int Value;
  }
}

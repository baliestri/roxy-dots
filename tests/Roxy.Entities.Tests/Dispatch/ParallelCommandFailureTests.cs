// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using static Roxy.Entities.Tests.Dispatch.DispatchFixtures;

namespace Roxy.Entities.Tests.Dispatch;

/// <summary>
///   Exercises a parallel traversal that records commands and whose work throws: nothing it recorded reaches the
///   buffer, whatever was there stays, and the next traversal records as if nothing had happened.
/// </summary>
[SuppressMessage("ReSharper", "AccessToDisposedClosure",
  Justification = "A traversal only returns after every thread finished, so nothing captured is disposed early.")]
public sealed class ParallelCommandFailureTests {
  public static TheoryData<int> Modes => [WORKERS, 0, -1];

  [Theory]
  [MemberData(nameof(Modes))]
  public void A_failure_leaves_the_buffer_as_it_was_before_the_traversal(int workers) {
    using var pool = workers < 0 ? null : new WorkerPool(workers);
    using var world = CreateDispatchRuntime(pool).CreateWorld();
    var entities = CreateHealthy(world, MANY);
    using var commands = world.CreateCommandBuffer();
    commands.Destroy(entities[0]);
    commands.Add(commands.Create(), new Health(5));
    var before = commands.GetStatistics();
    var recorded = world.GetStatistics().CommandsRecorded;
    var query = world.Query().Read<Health>().Prepare();
    // The chunk that fails is not the first, so chunks before it recorded and finished.
    var threshold = MANY / 2;

    Assert.Throws<ChunkFailure>(() => Record(query, new FailingRecording(first => first >= threshold), commands));

    Assert.Equal(before.Count, commands.GetStatistics().Count);
    Assert.Equal(before.PayloadBytes, commands.GetStatistics().PayloadBytes);
    Assert.Equal(before.TotalRecorded, commands.GetStatistics().TotalRecorded);
    Assert.Equal(recorded, world.GetStatistics().CommandsRecorded);
    Assert.Equal(CommandBufferState.Recording, commands.State);
    // The creation recorded before the traversal is still the buffer's own.
    Assert.Equal(PlaybackError.None, commands.Playback().Error);
    Assert.Equal((uint)MANY, world.EntityCount);
  }

  [Theory]
  [MemberData(nameof(Modes))]
  public void The_traversal_after_a_failure_records_as_if_nothing_had_happened(int workers) {
    using var pool = workers < 0 ? null : new WorkerPool(workers);
    using var world = CreateDispatchRuntime(pool).CreateWorld();
    CreateHealthy(world, MANY);
    using var expected = world.CreateCommandBuffer();
    using var actual = world.CreateCommandBuffer();
    RecordSequentially(world, expected);
    var query = world.Query().Read<Health>().Prepare();
    Assert.Throws<ChunkFailure>(() => Record(query, new FailingRecording(static _ => true), actual));

    Record(query, new Recording(), actual);

    AssertSameRecording(expected, actual);
  }

  [Fact]
  public void The_failure_of_one_thread_discards_what_the_others_recorded() {
    using var pool = new WorkerPool(WORKERS);
    using var world = CreateDispatchRuntime(pool).CreateWorld();
    CreateHealthy(world, MANY);
    using var commands = world.CreateCommandBuffer();
    using var rendezvous = new Rendezvous();
    var query = world.Query().Read<Health>().Prepare();

    // Only the first chunk fails, and not before a second thread is recording a chunk of its own.
    Assert.Throws<ChunkFailure>(() => Record(query, new FailingRecording(static first => first == 0, rendezvous),
      commands));

    Assert.True(rendezvous.Threads >= 2);
    Assert.Equal(0, commands.GetStatistics().Count);
    Assert.Equal(0, world.GetStatistics().CommandsRecorded);
  }

  private static void Record(PreparedQuery query, IReadChunkWork work, CommandBuffer commands) {
    using var scope = query.Read();
    scope.ForEachParallel(work, commands);
  }
}

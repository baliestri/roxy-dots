// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using static Roxy.Entities.Tests.Dispatch.DispatchFixtures;

namespace Roxy.Entities.Tests.Dispatch;

/// <summary>
///   Exercises the staging buffers of a World when more than one parallel traversal records commands for it at
///   the same time: each one gets buffers of its own, and none of them sees what another recorded.
/// </summary>
[SuppressMessage("ReSharper", "AccessToDisposedClosure",
  Justification = "Threads are joined before anything they capture is disposed.")]
public sealed class StagingPoolTests {
  private const int SLOTS = 16;

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void Two_traversals_recording_for_one_World_at_the_same_time_do_not_mix_their_commands(bool withWorkers) {
    using var pool = new WorkerPool(WORKERS);
    using var world = CreateDispatchRuntime(withWorkers ? pool : null).CreateWorld();
    CreateHealthy(world, MANY);
    using var expected = world.CreateCommandBuffer();
    RecordSequentially(world, expected);
    var first = world.Query().Read<Health>().Prepare();
    var second = world.Query().Read<Health>().Read<Position>().All<Health>().Prepare();
    var third = world.Query().Read<Health>().Prepare();
    using var firstCommands = world.CreateCommandBuffer();
    using var secondCommands = world.CreateCommandBuffer();

    for (var round = 0; round < 10; round++) {
      firstCommands.Reset();
      secondCommands.Reset();
      Exception? failure = null;
      using (world.OpenBatch(SLOTS)) {
        using var start = new Barrier(2);
        var secondQuery = round % 2 == 0 ? third : second;
        var a = new Thread(() => Record(first, firstCommands, start, ref failure));
        var b = new Thread(() => Record(secondQuery, secondCommands, start, ref failure));
        a.Start();
        b.Start();
        Assert.True(a.Join(Limit));
        Assert.True(b.Join(Limit));
      }

      Assert.Null(failure);

      AssertSameRecording(expected, firstCommands);
      // The second query also reads Position, which no entity has, so it selects nothing on odd rounds.
      if (round % 2 == 0) {
        AssertSameRecording(expected, secondCommands);
      }
      else {
        Assert.Equal(0, secondCommands.GetStatistics().Count);
      }
    }
  }

  [Fact]
  public void The_work_still_cannot_start_a_traversal_that_records_commands() {
    using var world = CreateDispatchRuntime(null).CreateWorld();
    CreateHealthy(world, MANY);
    using var commands = world.CreateCommandBuffer();
    using var inner = world.CreateCommandBuffer();
    var query = world.Query().Read<Health>().Prepare();
    var other = world.Query().Read<Health>().Prepare();

    var thrown = Assert.Throws<InvalidOperationException>(() =>
    {
      using var scope = query.Read();
      scope.ForEachParallel(new Nesting(other, inner), commands);
    });

    Assert.Contains("inside", thrown.Message, StringComparison.Ordinal);
    Assert.Equal(0, commands.GetStatistics().Count);
    Assert.Equal(0, inner.GetStatistics().Count);
  }

  [Fact]
  public void Appending_to_a_staging_buffer_is_not_counted_by_the_World() {
    using var world = CreateDispatchRuntime(null).CreateWorld();
    using var source = world.CreateStagingBuffer();
    using var target = world.CreateStagingBuffer();
    var mark = source.BeginSegment();
    source.Destroy(world.Create());
    source.Add(source.Create(), new Health(1));
    var before = world.GetStatistics().CommandsRecorded;

    target.Append(source, source.Since(mark));

    Assert.Equal(3, target.GetStatistics().Count);
    Assert.Equal(before, world.GetStatistics().CommandsRecorded);
  }

  // A failure on a thread is handed back instead of ending the test process.
  private static void Record(PreparedQuery query, CommandBuffer commands, Barrier start, ref Exception? failure) {
    try {
      start.SignalAndWait(Limit);
      using var scope = query.Read();
      scope.ForEachParallel(new Recording(), commands);
    }
    catch (Exception exception) {
      Interlocked.CompareExchange(ref failure, exception, null);
    }
  }

  private sealed class Nesting(PreparedQuery other, CommandBuffer inner) : IReadChunkWork {
    public void Execute(QueryReadChunk chunk) {
      using var scope = other.Read();
      scope.ForEachParallel(new Recording(), inner);
    }
  }
}

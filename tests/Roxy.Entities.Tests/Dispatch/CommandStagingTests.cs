// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under zlib license.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Roxy.Entities.Tests.Fixtures;
using static Roxy.Entities.Tests.Dispatch.DispatchFixtures;

namespace Roxy.Entities.Tests.Dispatch;

/// <summary>
///   Exercises the buffers a parallel run records into and how what they hold reaches the buffer of the run: a
///   staging buffer writes nothing of the World, and a segment appended to another buffer is indistinguishable
///   from the same commands recorded there directly.
/// </summary>
[SuppressMessage("ReSharper", "AccessToDisposedClosure",
  Justification = "Threads are joined, and lambdas run, before anything they capture is disposed.")]
public sealed class CommandStagingTests {
  [Fact]
  public void A_staging_buffer_records_every_kind_of_command_without_the_World_counting_it() {
    using var world = CreateDispatchRuntime(null).CreateWorld();
    var entity = world.Create();
    world.Add(entity, new Health(1));
    using var staging = world.CreateStagingBuffer();
    var before = world.GetStatistics().CommandsRecorded;

    RecordEverything(staging, entity, 7);

    Assert.Equal(before, world.GetStatistics().CommandsRecorded);
    Assert.Equal(8, staging.GetStatistics().Count);
  }

  [Fact]
  public void An_appended_segment_is_what_recording_the_same_commands_directly_leaves() {
    using var world = CreateDispatchRuntime(null).CreateWorld();
    var entity = world.Create();
    world.Add(entity, new Health(1));
    using var direct = world.CreateCommandBuffer();
    using var target = world.CreateCommandBuffer();
    using var staging = world.CreateStagingBuffer();
    RecordEverything(direct, entity, 7);

    var mark = staging.BeginSegment();
    RecordEverything(staging, entity, 7);
    target.Append(staging, staging.Since(mark));

    AssertSameRecording(direct, target);
  }

  [Fact]
  public void A_segment_appended_after_other_commands_keeps_its_creations_apart_from_theirs() {
    using var world = CreateDispatchRuntime(null).CreateWorld();
    using var direct = world.CreateCommandBuffer();
    using var target = world.CreateCommandBuffer();
    using var staging = world.CreateStagingBuffer();
    // Two creations recorded directly come first; the staged one must not be confused with either.
    foreach (var buffer in new[] { direct, target }) {
      buffer.Add(buffer.Create(), new Health(10));
      buffer.Add(buffer.Create(), new Health(20));
    }

    direct.Add(direct.Create(), new Health(30));
    // Something recorded before the segment, on the same staging buffer, stays behind.
    staging.Add(staging.Create(), new Health(-1));
    var mark = staging.BeginSegment();
    staging.Add(staging.Create(), new Health(30));
    target.Append(staging, staging.Since(mark));

    AssertSameRecording(direct, target);
    Assert.Equal(PlaybackError.None, target.Playback().Error);
    Assert.Equal(3u, world.EntityCount);
    Assert.Equal(60, SumOf(world));
  }

  [Fact]
  public void Segments_of_different_buffers_are_appended_in_the_order_asked() {
    using var world = CreateDispatchRuntime(null).CreateWorld();
    using var direct = world.CreateCommandBuffer();
    using var target = world.CreateCommandBuffer();
    using var first = world.CreateStagingBuffer();
    using var second = world.CreateStagingBuffer();
    var firstMark = first.BeginSegment();
    first.Add(first.Create(), new Health(1));
    var secondMark = second.BeginSegment();
    second.Add(second.Create(), new Health(2));
    second.Add(second.Create(), new Health(3));
    // The second buffer goes first, to show the order is the caller's and not the order of recording.
    target.Append(second, second.Since(secondMark));
    target.Append(first, first.Since(firstMark));

    direct.Add(direct.Create(), new Health(2));
    direct.Add(direct.Create(), new Health(3));
    direct.Add(direct.Create(), new Health(1));
    AssertSameRecording(direct, target);
  }

  [Fact]
  public void An_empty_segment_changes_nothing() {
    using var world = CreateDispatchRuntime(null).CreateWorld();
    using var target = world.CreateCommandBuffer();
    using var staging = world.CreateStagingBuffer();
    target.Destroy(world.Create());
    var before = target.GetStatistics();
    var recorded = world.GetStatistics().CommandsRecorded;

    target.Append(staging, staging.Since(staging.BeginSegment()));

    Assert.Equal(before, target.GetStatistics());
    Assert.Equal(recorded, world.GetStatistics().CommandsRecorded);
  }

  [Fact]
  public void Appended_commands_are_counted_once_by_the_World_and_by_the_buffer() {
    using var world = CreateDispatchRuntime(null).CreateWorld();
    var entity = world.Create();
    world.Add(entity, new Health(1));
    using var target = world.CreateCommandBuffer();
    using var staging = world.CreateStagingBuffer();
    var mark = staging.BeginSegment();
    RecordEverything(staging, entity, 1);
    var worldBefore = world.GetStatistics().CommandsRecorded;

    target.Append(staging, staging.Since(mark));

    Assert.Equal(worldBefore + 8, world.GetStatistics().CommandsRecorded);
    Assert.Equal(8, target.GetStatistics().Count);
    Assert.Equal(8, target.GetStatistics().TotalRecorded);
  }

  [Fact]
  public void Appending_to_a_buffer_that_is_not_recording_fails_and_appends_nothing() {
    using var world = CreateDispatchRuntime(null).CreateWorld();
    using var target = world.CreateCommandBuffer();
    using var staging = world.CreateStagingBuffer();
    var mark = staging.BeginSegment();
    staging.Destroy(world.Create());
    target.Playback();

    Assert.Throws<InvalidOperationException>(() => target.Append(staging, staging.Since(mark)));
    Assert.Equal(0, target.GetStatistics().Count);
  }

  [Fact]
  public void Commands_recorded_for_another_World_are_not_appended() {
    var runtime = CreateDispatchRuntime(null);
    using var world = runtime.CreateWorld();
    using var other = runtime.CreateWorld();
    using var target = world.CreateCommandBuffer();
    using var staging = other.CreateStagingBuffer();
    var mark = staging.BeginSegment();
    staging.Destroy(other.Create());

    Assert.Throws<ArgumentException>(() => target.Append(staging, staging.Since(mark)));
    Assert.Equal(0, target.GetStatistics().Count);
  }

  [Fact]
  public void A_creation_of_an_earlier_segment_is_no_longer_a_target() {
    using var world = CreateDispatchRuntime(null).CreateWorld();
    using var staging = world.CreateStagingBuffer();
    staging.BeginSegment();
    var earlier = staging.Create();
    // Still the same segment: the creation is a target.
    staging.Add(earlier, new Health(1));
    staging.BeginSegment();

    var thrown = Assert.Throws<InvalidOperationException>(() => staging.Add(earlier, new Position(Vector3.One)));
    Assert.Contains("parallel run", thrown.Message, StringComparison.Ordinal);
    Assert.Equal(2, staging.GetStatistics().Count);
  }

  [Fact]
  public void A_creation_of_a_staging_buffer_cannot_be_resolved_by_any_buffer() {
    using var world = CreateDispatchRuntime(null).CreateWorld();
    using var target = world.CreateCommandBuffer();
    using var staging = world.CreateStagingBuffer();
    var mark = staging.BeginSegment();
    var created = staging.Create();
    target.Append(staging, staging.Since(mark));
    staging.Reset();
    Assert.Equal(PlaybackError.None, target.Playback().Error);

    foreach (var buffer in new[] { target, staging }) {
      Assert.False(buffer.TryResolve(created, out var entity));
      Assert.Equal(default, entity);
      var thrown = Assert.Throws<InvalidOperationException>(() => buffer.Resolve(created));
      Assert.Contains("parallel run", thrown.Message, StringComparison.Ordinal);
    }

    // And after its buffer started over it is no target either.
    var stale = Assert.Throws<InvalidOperationException>(() => staging.Destroy(created));
    Assert.Contains("parallel run", stale.Message, StringComparison.Ordinal);
  }

  [Fact]
  public void A_record_that_targets_a_creation_outside_its_segment_is_not_appended() {
    using var world = CreateDispatchRuntime(null).CreateWorld();
    using var target = world.CreateCommandBuffer();
    using var staging = world.CreateStagingBuffer();
    var whole = staging.BeginSegment();
    var created = staging.Create();
    var afterCreation = staging.Mark();
    staging.Add(created, new Health(1));

    // A segment cut after the creation leaves its target behind.
    Assert.Throws<InvalidOperationException>(() => target.Append(staging, staging.Since(afterCreation)));
    Assert.Equal(0, target.GetStatistics().Count);
    // The whole segment is fine.
    target.Append(staging, staging.Since(whole));
    Assert.Equal(2, target.GetStatistics().Count);
  }

  [Fact]
  public void Appending_into_reserved_capacity_does_not_allocate() {
    using var world = CreateDispatchRuntime(null).CreateWorld();
    var entity = world.Create();
    world.Add(entity, new Health(1));
    using var target = world.CreateCommandBuffer(64, 1024);
    using var staging = world.CreateStagingBuffer();
    var mark = staging.BeginSegment();
    RecordEverything(staging, entity, 3);
    var segment = staging.Since(mark);
    target.Append(staging, segment);
    target.Reset();

    var before = GC.GetAllocatedBytesForCurrentThread();
    target.Append(staging, segment);
    target.Append(staging, segment);
    var after = GC.GetAllocatedBytesForCurrentThread();

    Assert.Equal(before, after);
    Assert.Equal(16, target.GetStatistics().Count);
  }

  [Fact]
  public void Threads_recording_into_their_own_staging_buffers_do_not_disturb_each_other_or_the_World() {
    const int THREADS = 4;
    const int COMMANDS = 50_000;
    using var world = CreateDispatchRuntime(null).CreateWorld();
    var entity = world.Create();
    world.Add(entity, new Health(0));
    var before = world.GetStatistics().CommandsRecorded;
    var buffers = new CommandBuffer[THREADS];
    for (var index = 0; index < THREADS; index++) buffers[index] = world.CreateStagingBuffer();
    using var start = new Barrier(THREADS);
    var workers = new Thread[THREADS];
    var started = 0;
    for (var index = 0; index < THREADS; index++) {
      var buffer = buffers[index];
      var value = index;
      workers[index] = new Thread(() =>
      {
        if (start.SignalAndWait(Limit)) {
          Interlocked.Increment(ref started);
        }

        for (var command = 0; command < COMMANDS; command++) buffer.Set(entity, new Health(value));
      });
      workers[index].Start();
    }

    foreach (var worker in workers) Assert.True(worker.Join(Limit));

    Assert.Equal(THREADS, started);
    Assert.Equal(before, world.GetStatistics().CommandsRecorded);
    for (var index = 0; index < THREADS; index++) {
      Assert.Equal(COMMANDS, buffers[index].GetStatistics().Count);
      // Every payload of a buffer is the value its own thread wrote.
      var storage = buffers[index].Storage;
      for (var command = 0; command < COMMANDS; command += 997) {
        var record = storage.GetRecord(command);
        Assert.Equal(index, BitConverter.ToInt32(storage.GetPayload(in record)));
      }

      buffers[index].Dispose();
    }
  }

  // One of each kind of command, with a creation that later records target.
  private static void RecordEverything(CommandBuffer buffer, Entity entity, int value) {
    var created = buffer.Create();
    buffer.Add(created, new Health(value));
    buffer.Add<Position>(created);
    buffer.Set(entity, new Health(value + 1));
    buffer.Add(entity, new EnableableComponents.Stunned(value));
    buffer.SetEnabled<EnableableComponents.Stunned>(entity, false);
    buffer.Remove<EnableableComponents.Stunned>(entity);
    buffer.Destroy(created);
  }

  private static void AssertSameRecording(CommandBuffer expected, CommandBuffer actual) {
    Assert.Equal(expected.Storage.Count, actual.Storage.Count);
    Assert.Equal(expected.Storage.PayloadBytes, actual.Storage.PayloadBytes);
    for (var index = 0; index < expected.Storage.Count; index++) {
      var expectedRecord = expected.Storage.GetRecord(index);
      var actualRecord = actual.Storage.GetRecord(index);
      Assert.Equal(expectedRecord, actualRecord);
      Assert.True(expected.Storage.GetPayload(in expectedRecord)
        .SequenceEqual(actual.Storage.GetPayload(in actualRecord)));
    }
  }
}

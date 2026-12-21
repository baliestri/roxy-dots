// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using Roxy.Entities.Tests.Fixtures;

namespace Roxy.Entities.Tests.Correctness;

public sealed class QueryCommandStatisticsTests {
  [Fact]
  public void Statistics_separate_recorded_commands_from_applied_prefix() {
    using var world = CreateRuntime().CreateWorld();
    var entity = world.Create();
    var query = world.Query().Read<Health>().Prepare();
    using var commands = world.CreateCommandBuffer();
    commands.Add(entity, new Health(1));
    commands.Add(entity, new Health(2));
    commands.Destroy(entity);
    Assert.Equal(3L, world.GetStatistics().CommandsRecorded);
    Assert.Equal(1, commands.Playback().AppliedCount);
    var statistics = world.GetStatistics();
    Assert.Equal(1L, statistics.CommandsExecuted);
    Assert.Equal(1, statistics.QueryPlanCount);
    Assert.Equal(1, statistics.QueryBindingCount);
    Assert.Equal(1L, commands.GetStatistics().TotalApplied);
    GC.KeepAlive(query);
  }

  [Fact]
  [SuppressMessage("ReSharper", "DisposeOnUsingVariable",
    Justification = "The buffer is disposed explicitly to prove World totals survive it; using keeps cleanup.")]
  public void Reset_and_dispose_never_decrease_world_totals() {
    using var world = CreateRuntime().CreateWorld();
    var entity = world.Create();
    using var commands = world.CreateCommandBuffer();
    commands.Add<Player>(entity);
    commands.Set(entity, new Health(1));
    Assert.Equal(new PlaybackResult(1, 1, PlaybackError.ComponentAbsent), commands.Playback());
    var buffer = commands.GetStatistics();
    commands.Reset();
    var reset = commands.GetStatistics();
    Assert.Equal(0, reset.Count);
    Assert.Equal(0, reset.PayloadBytes);
    Assert.Equal(buffer.CommandCapacity, reset.CommandCapacity);
    Assert.Equal(buffer.PayloadCapacity, reset.PayloadCapacity);
    Assert.Equal(2L, reset.TotalRecorded);
    Assert.Equal(1L, reset.TotalApplied);
    commands.Dispose();
    Assert.Throws<ObjectDisposedException>(() => commands.GetStatistics());
    var totals = world.GetStatistics();
    Assert.Equal(2L, totals.CommandsRecorded);
    Assert.Equal(1L, totals.CommandsExecuted);
  }

  [Fact]
  public void Buffers_of_one_world_add_up_and_worlds_stay_isolated() {
    using var world = CreateRuntime().CreateWorld();
    using var other = CreateRuntime().CreateWorld();
    var entity = world.Create();
    var stranger = other.Create();
    using var first = world.CreateCommandBuffer();
    using var second = world.CreateCommandBuffer();
    using var foreign = other.CreateCommandBuffer();
    first.Add(entity, new Health(1));
    second.Add<Player>(entity);
    second.Remove<Player>(entity);
    foreign.Destroy(stranger);
    Assert.True(first.Playback().Succeeded);
    Assert.True(second.Playback().Succeeded);
    var totals = world.GetStatistics();
    Assert.Equal(3L, totals.CommandsRecorded);
    Assert.Equal(3L, totals.CommandsExecuted);
    var isolated = other.GetStatistics();
    Assert.Equal(1L, isolated.CommandsRecorded);
    Assert.Equal(0L, isolated.CommandsExecuted);
    Assert.Equal(0, isolated.QueryPlanCount);
  }

  [Fact]
  public void Binding_count_includes_archetypes_without_chunks_and_every_matching_plan() {
    using var world = CreateRuntime().CreateWorld();
    var entity = world.Create();
    world.Add(entity, new Health(1));
    world.Remove<Health>(entity);
    var before = world.Query().All<Health>().Prepare();
    var after = world.Query().Read<Health>().Prepare();
    var statistics = world.GetStatistics();
    Assert.Equal(2, statistics.QueryPlanCount);
    // Both plans bind the retained [Health] archetype even though it currently owns no chunk.
    Assert.Equal(2, statistics.QueryBindingCount);
    Assert.Equal(1, statistics.ChunkCount);
    Assert.True(statistics.QueryGrowthEvents > 0);
    world.Add(entity, new Velocity());
    Assert.Equal(2, world.GetStatistics().QueryBindingCount);
    world.Add(entity, new Health(2));
    Assert.Equal(4, world.GetStatistics().QueryBindingCount);
    GC.KeepAlive(before);
    GC.KeepAlive(after);
  }

  [Fact]
  public void Command_arrays_are_not_native_payload_and_retained_payload_stays_zero() {
    using var world = CreateRuntime().CreateWorld();
    var entity = world.Create();
    world.Add(entity, new Health(1));
    var before = world.GetStatistics();
    using var commands = world.CreateCommandBuffer(4096, 4096 * 4);
    for (var index = 0; index < 4096; index++) commands.Set(entity, new Health(index));
    var after = world.GetStatistics();
    Assert.Equal(before.ActivePayloadBytes, after.ActivePayloadBytes);
    Assert.Equal(before.PeakPayloadBytes, after.PeakPayloadBytes);
    Assert.Equal(before.GrowthEvents, after.GrowthEvents);
    Assert.Equal(0L, after.RetainedPayloadBytes);
    Assert.True(commands.GetStatistics().PayloadCapacity >= 4096 * 4);
  }

  [Fact]
  public void Warm_statistics_snapshots_allocate_nothing() {
    using var world = CreateRuntime().CreateWorld();
    var entity = world.Create();
    using var commands = world.CreateCommandBuffer();
    commands.Add<Player>(entity);
    long checksum = 0;
    for (var iteration = 0; iteration < 128; iteration++) checksum += Snapshot(world, commands);
    var before = AllocationMeasurement.Start();
    for (var iteration = 0; iteration < 1000; iteration++) checksum += Snapshot(world, commands);
    var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
    Assert.Equal(0L, allocated);
    Assert.True(checksum > 0);
  }

  [Fact]
  public void Positional_constructor_and_deconstruction_keep_the_nine_storage_fields() {
    var statistics = new WorldStatistics(1, 2, 3, 4, 5, 6, 7, 8, 9);
    var (entities, slots, pages, archetypes, chunks, active, retained, peak, growth) = statistics;
    Assert.Equal((1u, 2u, 3, 4, 5, 6L, 7L, 8L, 9L), (entities, slots, pages, archetypes, chunks, active, retained,
      peak, growth));
    Assert.Equal(0, statistics.QueryPlanCount);
    Assert.Equal(0, statistics.QueryBindingCount);
    Assert.Equal(0L, statistics.QueryGrowthEvents);
    Assert.Equal(0L, statistics.CommandsRecorded);
    Assert.Equal(0L, statistics.CommandsExecuted);
    Assert.NotEqual(statistics, statistics with { CommandsExecuted = 1 });
  }

  private static long Snapshot(World world, CommandBuffer commands) {
    var totals = world.GetStatistics();
    var buffer = commands.GetStatistics();
    return totals.CommandsRecorded + totals.EntityCount + buffer.Count;
  }
}

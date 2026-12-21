// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.CompilerServices;
using Roxy.Entities.Tests.Fixtures;

namespace Roxy.Entities.Tests.Correctness;

public sealed class QueryCommandAllocationTests {
  private const int ENTITIES = 4096;
  private const int COMMANDS = 1000;

  [Fact]
  public void Warm_prepared_read_over_many_chunks_allocates_nothing() {
    var allocator = new TrackingNativeAllocator();
    using var world = CreateRuntime().CreateWorld(allocator);
    var query = CreateHealthWorld(world).Query().Read<Health>().Prepare();
    Assert.True(CountChunks(query) > 1);
    long checksum = 0;
    for (var iteration = 0; iteration < 128; iteration++) checksum += SumHealth(query);
    var native = NativeSnapshot(allocator);
    var before = AllocationMeasurement.Start();
    for (var iteration = 0; iteration < 1000; iteration++) checksum += SumHealth(query);
    var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
    Assert.Equal(0L, allocated);
    Assert.Equal(native, NativeSnapshot(allocator));
    Assert.True(checksum > 0);
  }

  [Fact]
  public void Warm_prepared_write_over_many_chunks_allocates_nothing() {
    var allocator = new TrackingNativeAllocator();
    using var world = CreateRuntime().CreateWorld(allocator);
    var query = CreateHealthWorld(world).Query().Write<Health>().Prepare();
    long checksum = 0;
    for (var iteration = 0; iteration < 128; iteration++) checksum += IncrementHealth(query);
    var native = NativeSnapshot(allocator);
    var before = AllocationMeasurement.Start();
    for (var iteration = 0; iteration < 1000; iteration++) checksum += IncrementHealth(query);
    var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
    Assert.Equal(0L, allocated);
    Assert.Equal(native, NativeSnapshot(allocator));
    Assert.True(checksum > 0);
  }

  [Fact]
  public void Recording_into_reserved_capacity_after_reset_allocates_nothing() {
    using var world = CreateRuntime().CreateWorld();
    var entity = world.Create();
    world.Add(entity, new Health(0));
    using var commands = world.CreateCommandBuffer(COMMANDS, COMMANDS * Unsafe.SizeOf<Health>());
    var value = new Health(3);
    RecordSets(commands, entity, in value);
    var reserved = commands.GetStatistics();
    var before = AllocationMeasurement.Start();
    for (var iteration = 0; iteration < 16; iteration++) RecordSets(commands, entity, in value);
    var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
    var after = commands.GetStatistics();
    Assert.Equal(0L, allocated);
    Assert.Equal(COMMANDS, after.Count);
    Assert.Equal(reserved.CommandCapacity, after.CommandCapacity);
    Assert.Equal(reserved.PayloadCapacity, after.PayloadCapacity);
    Assert.Equal(reserved.GrowthEvents, after.GrowthEvents);
  }

  [Fact]
  public void Warm_set_playback_on_existing_entities_allocates_nothing() {
    var allocator = new TrackingNativeAllocator();
    using var world = CreateRuntime().CreateWorld(allocator);
    var entity = world.Create();
    world.Add(entity, new Health(0));
    using var commands = world.CreateCommandBuffer(COMMANDS, COMMANDS * Unsafe.SizeOf<Health>());
    var value = new Health(5);
    long applied = 0;
    for (var iteration = 0; iteration < 8; iteration++) applied += RecordAndPlay(commands, entity, in value);
    var growth = commands.GetStatistics().GrowthEvents;
    var native = NativeSnapshot(allocator);
    var before = AllocationMeasurement.Start();
    for (var iteration = 0; iteration < 16; iteration++) applied += RecordAndPlay(commands, entity, in value);
    var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
    Assert.Equal(0L, allocated);
    Assert.Equal(native, NativeSnapshot(allocator));
    Assert.Equal(growth, commands.GetStatistics().GrowthEvents);
    Assert.Equal(24L * COMMANDS, applied);
    using var read = world.Read();
    Assert.Equal(5, read.Get<Health>(entity).Value);
  }

  private static World CreateHealthWorld(World world) {
    for (var index = 0; index < ENTITIES; index++) world.Add(world.Create(), new Health(index % 7 + 1));
    return world;
  }

  private static int SumHealth(PreparedQuery query) {
    var sum = 0;
    using var scope = query.Read();
    foreach (var chunk in scope) {
      var values = chunk.Read<Health>();
      for (var row = 0; row < values.Length; row++) sum += values[row].Value;
    }

    return sum;
  }

  private static int IncrementHealth(PreparedQuery query) {
    var sum = 0;
    using var scope = query.Write();
    foreach (var chunk in scope) {
      var values = chunk.Write<Health>();
      for (var row = 0; row < values.Length; row++) {
        values[row].Value = values[row].Value % 1000 + 1;
        sum += values[row].Value;
      }
    }

    return sum;
  }

  private static int CountChunks(PreparedQuery query) {
    var chunks = 0;
    using var scope = query.Read();
    foreach (var _ in scope) chunks++;
    return chunks;
  }

  private static void RecordSets(CommandBuffer commands, Entity entity, in Health value) {
    commands.Reset();
    for (var index = 0; index < COMMANDS; index++) commands.Set(entity, in value);
  }

  private static int RecordAndPlay(CommandBuffer commands, Entity entity, in Health value) {
    RecordSets(commands, entity, in value);
    return commands.Playback().AppliedCount;
  }

  // Zero managed bytes does not prove zero native allocation, so native activity is compared separately.
  private static (int ActiveBlocks, int AllocateCalls, int FreeCalls) NativeSnapshot(TrackingNativeAllocator allocator)
    => (allocator.ActiveBlocks, allocator.AllocateCalls, allocator.FreeCalls);
}

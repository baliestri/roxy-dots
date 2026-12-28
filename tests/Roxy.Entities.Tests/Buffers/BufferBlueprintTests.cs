// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using Roxy.Entities.Diagnostics;
using Roxy.Entities.Tests.Fixtures;
using static Roxy.Entities.Tests.Fixtures.TestBuffers;

namespace Roxy.Entities.Tests.Buffers;

[SuppressMessage("ReSharper", "AccessToDisposedClosure",
  Justification = "Every delegate runs before the method that creates it returns and disposes what it captures.")]
public sealed class BufferBlueprintTests {
  [Theory]
  [InlineData(0)]
  [InlineData(INLINE_ITEMS)]
  [InlineData(INLINE_ITEMS + 1)]
  [InlineData(60)]
  public void Entities_start_with_a_copy_of_the_elements(int count) {
    var allocator = new TrackingNativeAllocator();
    using (var world = CreateBufferRuntime().CreateWorld(allocator)) {
      var elements = Items(count);
      var builder = world.Blueprint().Add(new Health(5)).AddBuffer(elements).Add<Player>()
        .AddBuffer([new Outside(1), new Outside(2)]).Add<Link>();
      Array.Clear(elements);
      var blueprint = builder.Prepare();

      var first = blueprint.Create();
      var second = blueprint.Create(new Health(6));
      // What is done to one buffer does not reach the blueprint or the other entities.
      using (var write = world.Write()) {
        write.GetBuffer<Item>(first).Add(new Item(-1));
        write.GetBuffer<Outside>(first)[0] = new Outside(9);
      }

      var third = blueprint.Create();

      Assert.Equal(count > INLINE_ITEMS ? 6 : 3 + (count == INLINE_ITEMS ? 1 : 0),
        world.GetStatistics().BufferBlockCount);
      AssertItems(world, first, [.. Items(count), new Item(-1)]);
      foreach (var entity in new[] { second, third }) {
        AssertItems(world, entity, Items(count));
        using var read = world.Read();
        Assert.Equal([new Outside(1), new Outside(2)], read.GetBuffer<Outside>(entity).AsReadOnlySpan());
        Assert.True(read.GetBuffer<Link>(entity).IsEmpty);
        Assert.Equal(entity == second ? 6 : 5, read.Get<Health>(entity).Value);
      }

      world.ValidateInvariants();
    }

    Assert.Equal(0, allocator.ActiveBlocks);
  }

  [Theory]
  [InlineData(2)]
  [InlineData(9)]
  public void Many_entities_get_a_buffer_each_that_can_grow_inside_the_scope(int count) {
    const int MANY = 1000;
    var allocator = new TrackingNativeAllocator();
    using (var world = CreateBufferRuntime().CreateWorld(allocator)) {
      var blueprint = world.Blueprint().Add<Health>().AddBuffer(Items(count)).AddBuffer([new Outside(3)]).Prepare();
      // These rows are used again, so nothing they held may come back.
      var earlier = blueprint.Create();
      var kept = blueprint.Create();
      world.Destroy(earlier);
      var created = new List<Entity>();
      using (var scope = blueprint.CreateMany(MANY)) {
        foreach (var chunk in scope) {
          var items = chunk.WriteBuffers<Item>();
          Assert.Equal(chunk.Count, items.Count);
          for (var row = 0; row < items.Count; row++) {
            Assert.Equal(Items(count), items[row].AsReadOnlySpan());
            if (created.Count % 2 == 0) {
              items[row].AddRange(Items(20, count));
            }

            if (created.Count % 4 == 0) {
              chunk.WriteBuffers<Outside>()[row].Clear();
              chunk.WriteBuffers<Outside>()[row].TrimExcess();
            }

            created.Add(chunk.Entities[row]);
          }
        }
      }

      Assert.Equal(MANY, created.Count);
      AssertItems(world, kept, Items(count));
      for (var index = 0; index < MANY; index++) {
        AssertItems(world, created[index], Items(index % 2 == 0 ? count + 20 : count));
        using var read = world.Read();
        Assert.Equal(index % 4 == 0 ? 0 : 1, read.GetBuffer<Outside>(created[index]).Length);
      }

      world.ValidateInvariants();
    }

    Assert.Equal(0, allocator.ActiveBlocks);
  }

  [Fact]
  public void Memory_that_runs_out_creates_nothing_and_leaks_nothing() {
    var allocator = new TrackingNativeAllocator();
    using (var world = CreateBufferRuntime().CreateWorld(allocator)) {
      var blueprint = world.Blueprint().AddBuffer(Items(9)).AddBuffer([new Outside(1)]).Prepare();
      // One allocation for each buffer of each entity, and the last one is the chunk.
      for (var allocations = 0; allocations < 3; allocations++) {
        allocator.FailAllocationAfter(allocations);
        Assert.Throws<OutOfMemoryException>(() => blueprint.Create());
        AssertEmpty(world, allocator);
      }

      for (var allocations = 0; allocations < 21; allocations++) {
        allocator.FailAllocationAfter(allocations);
        Assert.Throws<OutOfMemoryException>(() => blueprint.CreateMany(10));
        AssertEmpty(world, allocator);
      }

      allocator.FailAllocationAfter(-1);
      blueprint.CreateMany(10).Dispose();
      Assert.Equal(20, world.GetStatistics().BufferBlockCount);
      world.ValidateInvariants();
    }

    Assert.Equal(0, allocator.ActiveBlocks);
  }

  [Theory]
  [InlineData((int)PreparationStage.EntityPage)]
  [InlineData((int)PreparationStage.TargetAppend)]
  [InlineData((int)PreparationStage.ChunkMetadata)]
  public void A_creation_that_fails_after_its_memory_was_reserved_frees_it(int stageValue) {
    var allocator = new TrackingNativeAllocator();
    var faults = new PreparationFaults();
    using var world = CreateBufferRuntime().CreateWorld(allocator, faults);
    var blueprint = world.Blueprint().AddBuffer(Items(9)).Prepare();
    foreach (var create in new Action[] { () => blueprint.Create(), () => blueprint.CreateMany(5) }) {
      faults.Arm((PreparationStage)stageValue);
      Assert.Throws<OutOfMemoryException>(create);
      AssertEmpty(world, allocator);
    }

    blueprint.Create();
    world.ValidateInvariants();
  }

  [Fact]
  public void Buffers_the_blueprint_cannot_take_or_show_are_refused() {
    using var world = CreateBufferRuntime().CreateWorld();
    var builder = world.Blueprint().Add<Health>().AddBuffer(Items(1));
    Assert.Throws<InvalidOperationException>(() => builder.AddBuffer(Items(1)));
    Assert.Throws<InvalidOperationException>(builder.Add<Item>);
    Assert.Throws<InvalidOperationException>(() => builder.AddBuffer<Unregistered>([default]));
    var blueprint = builder.Prepare();
    BlueprintChunk ended = default;
    using (var scope = blueprint.CreateMany(1)) {
      foreach (var chunk in scope) ended = chunk;
      AssertRefused(ended, static chunk => chunk.WriteBuffers<Outside>());
      AssertRefused(ended, static chunk => chunk.WriteBuffers<Unregistered>());
      AssertRefused(ended, static chunk => chunk.Write<Item>());
      Assert.Equal(1, ended.WriteBuffers<Item>()[0].Length);
    }

    AssertRefused(ended, static chunk => chunk.WriteBuffers<Item>());
  }

  [Fact]
  public void Creating_many_allocates_no_managed_memory_after_warm_up() {
    using var world = CreateBufferRuntime().CreateWorld();
    var blueprint = world.Blueprint().AddBuffer(Items(2)).AddBuffer([new Outside(1), new Outside(2)]).Prepare();
    var created = new Entity[64];
    blueprint.Create();
    for (var iteration = 0; iteration < 8; iteration++) CreateAndDestroy(world, blueprint, created);

    var before = AllocationMeasurement.Start();
    for (var iteration = 0; iteration < 64; iteration++) CreateAndDestroy(world, blueprint, created);
    var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

    Assert.Equal(0L, allocated);
    Assert.Equal(1, world.GetStatistics().BufferBlockCount);
  }

  private static void CreateAndDestroy(World world, EntityBlueprint blueprint, Entity[] created) {
    var count = 0;
    using (var scope = blueprint.CreateMany(created.Length)) {
      foreach (var chunk in scope) {
        chunk.Entities.CopyTo(created.AsSpan(count));
        count += chunk.Count;
      }
    }

    foreach (var entity in created) world.Destroy(entity);
  }

  // A chunk cannot be captured, so Assert.Throws cannot be used.
  private static void AssertRefused(BlueprintChunk chunk, ChunkAction action) {
    var refused = false;
    try {
      action(chunk);
    }
    catch (InvalidOperationException) {
      refused = true;
    }

    Assert.True(refused);
  }

  private static void AssertEmpty(World world, TrackingNativeAllocator allocator) {
    Assert.Equal(0u, world.EntityCount);
    Assert.Equal(0, world.GetStatistics().BufferBlockCount);
    Assert.Equal(0, allocator.ActiveBlocks);
    world.ValidateInvariants();
  }

  private static void AssertItems(World world, Entity entity, Item[] expected) {
    using var read = world.Read();
    Assert.Equal(expected, read.GetBuffer<Item>(entity).AsReadOnlySpan());
  }

  private delegate void ChunkAction(BlueprintChunk chunk);
}

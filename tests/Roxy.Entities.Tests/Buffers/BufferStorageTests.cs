// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Runtime.InteropServices;
using Roxy.Entities.Tests.Fixtures;
using static Roxy.Entities.Tests.Fixtures.TestBuffers;

namespace Roxy.Entities.Tests.Buffers;

[SuppressMessage("ReSharper", "AccessToDisposedClosure",
  Justification = "Every delegate runs before the method that creates it returns and disposes what it captures.")]
public sealed class BufferStorageTests {
  [Fact]
  public void Adding_and_removing_other_components_keeps_the_contents() {
    var allocator = new TrackingNativeAllocator();
    using var world = CreateBufferRuntime().CreateWorld(allocator);
    var inline = Create(world, 3);
    var outside = Create(world, 30);
    var blocks = world.GetStatistics().BufferBlockCount;

    foreach (var entity in new[] { inline, outside }) {
      world.Add(entity, new Health(7));
      world.Add<Player>(entity);
      world.AddBuffer(entity, [new Link(inline)]);
      world.Remove<Health>(entity);
      world.ValidateInvariants();
    }

    AssertItems(world, inline, 3);
    AssertItems(world, outside, 30);
    using (var read = world.Read()) {
      Assert.Equal([new Link(inline)], read.GetBuffer<Link>(outside).AsReadOnlySpan());
    }

    // The memory moved with its owner instead of being copied.
    Assert.Equal(blocks, world.GetStatistics().BufferBlockCount);
  }

  [Fact]
  public void Removing_a_buffer_frees_only_its_memory() {
    var allocator = new TrackingNativeAllocator();
    using var world = CreateBufferRuntime().CreateWorld(allocator);
    var entity = Create(world, 30);
    world.AddBuffer(entity, [new Outside(1), new Outside(2)]);
    Assert.Equal(2, world.GetStatistics().BufferBlockCount);

    world.Remove<Item>(entity);

    Assert.Equal(1, world.GetStatistics().BufferBlockCount);
    Assert.Equal(16, world.GetStatistics().BufferBytes);
    world.ValidateInvariants();
    using (var read = world.Read()) {
      Assert.False(read.Has<Item>(entity));
      Assert.Equal([new Outside(1), new Outside(2)], read.GetBuffer<Outside>(entity).AsReadOnlySpan());
    }

    world.Add<Item>(entity);
    AssertItems(world, entity, 0);
  }

  [Fact]
  public void Destroying_an_entity_frees_every_buffer_it_has() {
    var allocator = new TrackingNativeAllocator();
    using var world = CreateBufferRuntime().CreateWorld(allocator);
    var first = Create(world, 30);
    var second = Create(world, 40);
    var third = Create(world, 50);
    foreach (var entity in new[] { first, second, third }) world.AddBuffer(entity, [new Outside(1)]);

    // The last row takes the place of the first one, with its memory.
    world.Destroy(first);
    world.ValidateInvariants();
    Assert.Equal(4, world.GetStatistics().BufferBlockCount);
    AssertItems(world, second, 40);
    AssertItems(world, third, 50);

    world.Destroy(third);
    world.Destroy(second);
    Assert.Equal(0, world.GetStatistics().BufferBlockCount);
    Assert.Equal(0, world.GetStatistics().BufferBytes);
    Assert.Equal(0, allocator.ActiveBlocks);
  }

  [Fact]
  public void Playback_frees_what_it_destroys_and_removes() {
    var allocator = new TrackingNativeAllocator();
    using var world = CreateBufferRuntime().CreateWorld(allocator);
    var first = Create(world, 30);
    var second = Create(world, 40);
    using var commands = world.CreateCommandBuffer();
    commands.Destroy(first);
    commands.Remove<Item>(second);
    var created = commands.Create();
    commands.Add<Item>(created);

    Assert.Equal(PlaybackError.None, commands.Playback().Error);

    Assert.Equal(0, world.GetStatistics().BufferBlockCount);
    AssertItems(world, commands.Resolve(created), 0);
    world.ValidateInvariants();
  }

  [Fact]
  public void Disposing_the_World_frees_every_buffer() {
    var allocator = new TrackingNativeAllocator();
    using (var world = CreateBufferRuntime().CreateWorld(allocator)) {
      // Enough for several chunks, in more than one archetype.
      for (var index = 0; index < 2000; index++) {
        var entity = Create(world, index % 9);
        if (index % 3 == 0) {
          world.AddBuffer(entity, [new Outside(index)]);
        }
      }

      Assert.True(world.GetStatistics().ChunkCount > 3);
      Assert.True(world.GetStatistics().BufferBlockCount > 1000);
      world.ValidateInvariants();
    }

    Assert.Equal(0, allocator.ActiveBlocks);
    Assert.Equal(allocator.AllocateCalls, allocator.FreeCalls);
  }

  [Fact]
  public void Random_structural_changes_match_a_model() {
    var allocator = new TrackingNativeAllocator();
    using (var world = CreateBufferRuntime().CreateWorld(allocator)) {
      var random = new Random(43);
      var model = new Dictionary<Entity, (int Items, bool HasPosition)>();
      for (var step = 0; step < 4000; step++) {
        if (model.Count < 20 ||
            random.Next(3) == 0) {
          var count = random.Next(12);
          model.Add(Create(world, count), (count, false));
          continue;
        }

        var (entity, state) = model.ElementAt(random.Next(model.Count));
        switch (random.Next(4)) {
          case 0:
            world.Destroy(entity);
            model.Remove(entity);
            break;
          case 1 when state.HasPosition:
            world.Remove<Position>(entity);
            model[entity] = state with { HasPosition = false };
            break;
          case 1:
            world.Add(entity, new Position(new Vector3(step)));
            model[entity] = state with { HasPosition = true };
            break;
          case 2:
            world.Remove<Item>(entity);
            world.AddBuffer(entity, Items(step % 7));
            model[entity] = state with { Items = step % 7 };
            break;
          default:
            using (var write = world.Write()) {
              write.GetBuffer<Item>(entity).Add(new Item(state.Items));
            }

            model[entity] = state with { Items = state.Items + 1 };
            break;
        }
      }

      world.ValidateInvariants();
      foreach (var (entity, state) in model) AssertItems(world, entity, state.Items);
    }

    Assert.Equal(0, allocator.ActiveBlocks);
  }

  [Theory]
  [InlineData(2)]
  [InlineData(30)]
  public void AddBuffer_copies_elements_of_another_buffer_of_the_same_entity(int count) {
    using var world = new RuntimeBuilder().RegisterBuffer<Item>(nameof(Item), inlineCapacity: 4)
      .RegisterBuffer<Outside>(nameof(Outside), inlineCapacity: 4).Build().CreateWorld();
    var entity = world.Create();
    world.AddBuffer(entity, [.. Enumerable.Range(0, count).Select(static value => new Outside(value))]);
    ReadOnlySpan<Item> elements;
    using (var read = world.Read()) {
      elements = MemoryMarshal.Cast<Outside, Item>(
        read.GetBuffer<Outside>(entity).AsReadOnlySpan());
    }

    var expected = elements.ToArray();
    world.AddBuffer(entity, elements);

    using var after = world.Read();
    Assert.Equal(expected, after.GetBuffer<Item>(entity).AsReadOnlySpan());
  }

  [Fact]
  public void AddBuffer_fails_without_changing_anything() {
    var allocator = new TrackingNativeAllocator();
    using var world = CreateBufferRuntime().CreateWorld(allocator);
    var entity = Create(world, 30);
    var other = world.Create();

    Assert.Throws<InvalidOperationException>(() => world.AddBuffer(entity, Items(30)));
    Assert.Throws<InvalidOperationException>(() => world.AddBuffer<Unregistered>(entity, [default]));
    Assert.Throws<InvalidOperationException>(() => world.AddBuffer<Outside>(default(Entity), [default]));
    using (world.Read()) {
      Assert.Throws<InvalidOperationException>(() => world.AddBuffer<Outside>(entity, [default]));
    }

    // The first allocation is the memory of the elements, and the second one the new chunk.
    for (var skipped = 0; skipped < 2; skipped++) {
      allocator.FailAllocationAfter(skipped);
      Assert.Throws<OutOfMemoryException>(() => world.AddBuffer(other, [new Outside(1)]));
      Assert.Equal(1, world.GetStatistics().BufferBlockCount);
      world.ValidateInvariants();
    }

    AssertItems(world, entity, 30);
    world.AddBuffer(other, [new Outside(1)]);
  }

  [Fact]
  public void Components_added_without_elements_are_empty_buffers() {
    using var world = CreateBufferRuntime().CreateWorld();
    // The rows of these entities are reused, so what they held must not come back.
    Entity[] earlier = [.. Enumerable.Range(0, 10).Select(_ => Create(world, 4))];
    var keep = Create(world, 1);
    foreach (var entity in earlier) world.Destroy(entity);

    var added = world.Create();
    world.Add<Item>(added);
    var blueprint = world.Blueprint().Add<Item>().Add<Outside>().Prepare();
    var single = blueprint.Create();
    Entity[] many;
    using (var scope = blueprint.CreateMany(3)) {
      var created = new List<Entity>();
      foreach (var chunk in scope) created.AddRange(chunk.Entities);
      many = [.. created];
    }

    foreach (var entity in new[] { added, single }.Concat(many)) AssertItems(world, entity, 0);
    AssertItems(world, keep, 1);
    world.ValidateInvariants();
  }

  private static Entity Create(World world, int items) {
    var entity = world.Create();
    world.AddBuffer(entity, Items(items));
    return entity;
  }

  private static void AssertItems(World world, Entity entity, int count) {
    using var read = world.Read();
    Assert.Equal(Items(count), read.GetBuffer<Item>(entity).AsReadOnlySpan());
  }
}

// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Storage;
using Roxy.Entities.Tests.Fixtures;
using static Roxy.Entities.Tests.Fixtures.TestBuffers;

namespace Roxy.Entities.Tests.Buffers;

public sealed class WriteBufferTests {
  [Fact]
  public void Random_operations_match_a_list() {
    Compare(3, static value => new Small((byte)value));
    Compare(null, static value => new Small((byte)value));
    Compare(0, static value => new Item(value));
    Compare(1, static value => new Item(value));
    Compare(null, static value => new Item(value));
    Compare(5, static value => new Triple(value, -value, value * 3));
    Compare(2, static value => new Link(new Entity(1, (uint)value, 3)));
    Compare(null, static value => new Large(value));
    Compare(2, static value => new Large(value));
  }

  [Fact]
  public void Elements_stay_in_the_chunk_until_there_is_no_room() {
    var allocator = new TrackingNativeAllocator();
    using var world = CreateBufferRuntime().CreateWorld(allocator);
    var entity = CreateWithItems(world, 0);
    var before = allocator.AllocateCalls;
    using var write = world.Write();
    var buffer = write.GetBuffer<Item>(entity);
    Assert.True(buffer.IsEmpty);
    Assert.Equal(INLINE_ITEMS, buffer.Capacity);

    buffer.AddRange(Items(INLINE_ITEMS));
    Assert.Equal(before, allocator.AllocateCalls);
    Assert.Equal((0, 0L), Usage(world));

    buffer.Add(new Item(INLINE_ITEMS));
    Assert.Equal(before + 1, allocator.AllocateCalls);
    Assert.Equal(INLINE_ITEMS * 2, buffer.Capacity);
    Assert.Equal((1, INLINE_ITEMS * 2 * 4L), Usage(world));
    Assert.Equal(Items(INLINE_ITEMS + 1), buffer.AsSpan());
    Assert.False(buffer.IsEmpty);
  }

  [Fact]
  public void Room_doubles_or_is_what_was_asked_for_and_is_at_least_four() {
    using var world = CreateBufferRuntime().CreateWorld();
    var entity = world.Create();
    world.Add<Outside>(entity);
    using var write = world.Write();
    var buffer = write.GetBuffer<Outside>(entity);

    Assert.Equal(0, buffer.Capacity);
    buffer.Add(new Outside(1));
    Assert.Equal(4, buffer.Capacity);
    buffer.EnsureCapacity(5);
    Assert.Equal(8, buffer.Capacity);
    buffer.EnsureCapacity(8);
    Assert.Equal(8, buffer.Capacity);
    buffer.Resize(100);
    Assert.Equal(100, buffer.Capacity);
    Assert.Equal(new Outside(1), buffer[0]);
  }

  [Fact]
  public void Only_TrimExcess_gives_room_back() {
    var allocator = new TrackingNativeAllocator();
    using var world = CreateBufferRuntime().CreateWorld(allocator);
    var entity = CreateWithItems(world, 20);
    var blocks = allocator.ActiveBlocks;
    using var write = world.Write();
    var buffer = write.GetBuffer<Item>(entity);

    buffer.EnsureCapacity(30);
    buffer.Resize(10);
    Assert.Equal(40, buffer.Capacity);
    buffer.TrimExcess();
    Assert.Equal(10, buffer.Capacity);
    Assert.Equal((1, 40L), Usage(world));
    var calls = allocator.AllocateCalls;
    buffer.TrimExcess();
    Assert.Equal(calls, allocator.AllocateCalls);

    buffer.Clear();
    Assert.Equal(10, buffer.Capacity);
    buffer.AddRange(Items(3));
    buffer.TrimExcess();
    Assert.Equal(INLINE_ITEMS, buffer.Capacity);
    Assert.Equal(Items(3), buffer.AsReadOnlySpan());
    Assert.Equal((0, 0L), Usage(world));
    Assert.Equal(blocks - 1, allocator.ActiveBlocks);
    buffer.TrimExcess();
    Assert.Equal(Items(3), buffer.AsReadOnlySpan());
  }

  [Theory]
  [InlineData(3)]
  [InlineData(4)]
  [InlineData(8)]
  public void Elements_of_the_same_buffer_can_be_added(int count) {
    using var world = CreateBufferRuntime().CreateWorld();
    var entity = CreateWithItems(world, count);
    using var write = world.Write();
    var buffer = write.GetBuffer<Item>(entity);

    buffer.Add(in buffer[1]);
    Assert.Equal(new Item(1), buffer[count]);
    buffer.RemoveAt(count);
    buffer.TrimExcess();
    buffer.AddRange(buffer.AsSpan());
    Assert.Equal([.. Items(count), .. Items(count)], buffer.AsSpan());
  }

  [Fact]
  public void Resize_clears_what_is_new_unless_told_otherwise() {
    using var world = CreateBufferRuntime().CreateWorld();
    var entity = CreateWithItems(world, 4);
    using var write = world.Write();
    var buffer = write.GetBuffer<Item>(entity);

    buffer.Resize(1);
    buffer.Resize(3);
    Assert.Equal([new Item(0), default, default], buffer.AsSpan());
    buffer.Resize(9);
    Assert.Equal(9, buffer.Length);
    Assert.All(buffer.AsSpan()[1..].ToArray(), static item => Assert.Equal(default, item));
    buffer[8] = new Item(8);
    buffer.Resize(2);
    buffer.Resize(9, false);
    Assert.Equal(new Item(8), buffer[8]);
  }

  [Fact]
  public void Copies_and_readers_see_the_same_buffer() {
    using var world = CreateBufferRuntime().CreateWorld();
    var entity = CreateWithItems(world, 4);
    using (var write = world.Write()) {
      var first = write.GetBuffer<Item>(entity);
      var second = first;
      first.Add(new Item(4));
      second[0] = new Item(9);
      Assert.Equal(5, second.Length);
      Assert.Equal(new Item(9), first[0]);
    }

    using var read = world.Read();
    var buffer = read.GetBuffer<Item>(entity);
    Assert.Equal(5, buffer.Length);
    Assert.False(buffer.IsEmpty);
    Assert.Equal(new Item(4), buffer[4]);
  }

  [Fact]
  public void Invalid_arguments_are_refused() {
    using var world = CreateBufferRuntime().CreateWorld();
    var entity = CreateWithItems(world, 2);
    using (var write = world.Write()) {
      var opened = write.GetBuffer<Item>(entity);
      Refuse(opened, static buffer => buffer[2] = default);
      Refuse(opened, static buffer => buffer[-1] = default);
      Refuse(opened, static buffer => buffer.RemoveAt(2));
      Refuse(opened, static buffer => buffer.RemoveAt(-1));
      Refuse(opened, static buffer => buffer.RemoveAtSwapBack(2));
      Refuse(opened, static buffer => buffer.RemoveAtSwapBack(-1));
      Refuse(opened, static buffer => buffer.Resize(-1));
      Refuse(opened, static buffer => buffer.EnsureCapacity(-1));
      Assert.Equal(Items(2), opened.AsSpan());
    }

    Assert.Throws<ArgumentOutOfRangeException>(() =>
    {
      using var read = world.Read();
      return read.GetBuffer<Item>(entity)[2];
    });
  }

  [Fact]
  public void Default_values_are_refused() {
    Assert.Throws<InvalidOperationException>(static () => default(ReadBuffer<Item>).Length);
    Assert.Throws<InvalidOperationException>(static () => default(ReadBuffer<Item>).IsEmpty);
    Assert.Throws<InvalidOperationException>(static () => default(ReadBuffer<Item>)[0]);
    Assert.Throws<InvalidOperationException>(static () => default(ReadBuffer<Item>).AsReadOnlySpan().Length);
    Assert.Throws<InvalidOperationException>(static () => default(WriteBuffer<Item>).Length);
    Assert.Throws<InvalidOperationException>(static () => default(WriteBuffer<Item>).Capacity);
    Assert.Throws<InvalidOperationException>(static () => default(WriteBuffer<Item>).Add(default));
    Assert.Throws<InvalidOperationException>(static () => default(WriteBuffer<Item>).TrimExcess());
    Assert.Throws<ArgumentOutOfRangeException>(static () => default(ReadBuffers<Item>)[0].Length);
    Assert.Throws<ArgumentOutOfRangeException>(static () => default(WriteBuffers<Item>)[0].Length);
    Assert.Throws<InvalidOperationException>(static () => default(ReadBufferLookup<Item>).Has(default));
    Assert.Throws<InvalidOperationException>(static () => default(WriteBufferLookup<Item>).TryFind(default, out var _));
  }

  [Fact]
  public void Memory_that_runs_out_leaves_the_buffer_as_it_was() {
    var allocator = new TrackingNativeAllocator();
    using var world = CreateBufferRuntime().CreateWorld(allocator);
    var entity = CreateWithItems(world, 4);
    for (var round = 0; round < 2; round++) {
      using (var write = world.Write()) {
        var opened = write.GetBuffer<Item>(entity);
        var expected = opened.AsSpan().ToArray();
        FailNext<OutOfMemoryException>(allocator, opened, static buffer => buffer.Add(default));
        FailNext<OutOfMemoryException>(allocator, opened, static buffer => buffer.AddRange(Items(20)));
        FailNext<OutOfMemoryException>(allocator, opened, static buffer => buffer.Resize(50));
        FailNext<OutOfMemoryException>(allocator, opened, static buffer => buffer.EnsureCapacity(50));
        Assert.Equal(expected, opened.AsSpan());
        opened.Add(new Item(4));
        FailNext<OutOfMemoryException>(allocator, opened, static buffer => buffer.TrimExcess());
        Assert.Equal([.. expected, new Item(4)], opened.AsSpan());
        opened.TrimExcess();
      }

      world.ValidateInvariants();
    }
  }

  [Fact]
  public void A_length_no_int_can_count_is_refused() {
    using var world = new RuntimeBuilder().RegisterBuffer<Small>(nameof(Small), inlineCapacity: 1).Build()
      .CreateWorld();
    var entity = world.Create();
    world.Add<Small>(entity);

    var memory = new BufferMemory(new TrackingNativeAllocator());
    Assert.Throws<OutOfMemoryException>(() => GrowTo(memory, int.MaxValue + 1L));
    Assert.Equal((0, 0L), memory.Usage);
  }

  [Fact]
  public void Memory_is_not_changed_after_the_access_ends() {
    var allocator = new TrackingNativeAllocator();
    using var world = CreateBufferRuntime().CreateWorld(allocator);
    var entity = CreateWithItems(world, 4);
    var calls = allocator.AllocateCalls;

    Assert.Throws<InvalidOperationException>(() => AfterRelease(world, entity, static buffer => buffer.Add(default)));
    Assert.Throws<InvalidOperationException>(()
      => AfterRelease(world, entity, static buffer => buffer.EnsureCapacity(100)));
    Assert.Equal(calls, allocator.AllocateCalls);
    using (var write = world.Write()) {
      write.GetBuffer<Item>(entity).EnsureCapacity(100);
    }

    Assert.Throws<InvalidOperationException>(()
      => AfterRelease(world, entity, static buffer => buffer.TrimExcess()));
    world.ValidateInvariants();
  }

  private static Entity CreateWithItems(World world, int count) {
    var entity = world.Create();
    world.AddBuffer(entity, Items(count));
    return entity;
  }

  private static (int Count, long Bytes) Usage(World world) {
    var statistics = world.GetStatistics();
    return (statistics.BufferBlockCount, statistics.BufferBytes);
  }

  private static unsafe void GrowTo(BufferMemory memory, long required) {
    var header = default(BufferHeader);
    memory.Grow(&header, 1, 1, required, []);
  }

  private static void AfterRelease(World world, Entity entity, BufferAction<Item> action) {
    var write = world.Write();
    var buffer = write.GetBuffer<Item>(entity);
    write.Dispose();
    action(buffer);
  }

  private static void Refuse(WriteBuffer<Item> buffer, BufferAction<Item> action) {
    try {
      action(buffer);
    }
    catch (ArgumentOutOfRangeException) {
      return;
    }

    Assert.Fail("The argument was accepted.");
  }

  private static void FailNext<TException>(TrackingNativeAllocator allocator, WriteBuffer<Item> buffer,
    BufferAction<Item> action) where TException : Exception {
    allocator.FailNextAllocation();
    try {
      action(buffer);
    }
    catch (TException) {
      return;
    }

    Assert.Fail("The allocation was not needed.");
  }

  private static void Compare<T>(int? inlineCapacity, Func<int, T> create) where T : unmanaged, IBufferElement {
    var allocator = new TrackingNativeAllocator();
    using (var world = new RuntimeBuilder().RegisterBuffer<T>(typeof(T).Name, inlineCapacity: inlineCapacity).Build()
             .CreateWorld(allocator)) {
      var entity = world.Create();
      world.Add<T>(entity);
      var random = new Random(43);
      var expected = new List<T>();
      for (var step = 0; step < 3000; step++) {
        using var write = world.Write();
        var buffer = write.GetBuffer<T>(entity);
        var index = expected.Count == 0 ? 0 : random.Next(expected.Count);
        switch (random.Next(expected.Count == 0 ? 3 : 9)) {
          case 0 or 1 or 3:
            expected.Add(create(step));
            buffer.Add(create(step));
            break;
          case 2:
            T[] added = [.. Enumerable.Range(step, random.Next(12)).Select(create)];
            expected.AddRange(added);
            buffer.AddRange(added);
            break;
          case 4:
            expected.RemoveAt(index);
            buffer.RemoveAt(index);
            break;
          case 5:
            expected[index] = expected[^1];
            expected.RemoveAt(expected.Count - 1);
            buffer.RemoveAtSwapBack(index);
            break;
          case 6:
            expected[index] = create(-step);
            buffer[index] = create(-step);
            break;
          case 7:
            expected.RemoveRange(index, expected.Count - index);
            buffer.Resize(index);
            break;
          default:
            buffer.TrimExcess();
            Assert.True(buffer.Capacity >= buffer.Length);
            break;
        }

        Assert.Equal(expected.Count, buffer.Length);
        Assert.True(expected.ToArray().AsSpan().SequenceEqual(buffer.AsSpan()));
      }

      world.ValidateInvariants();
    }

    Assert.Equal(0, allocator.ActiveBlocks);
  }

  private delegate void BufferAction<T>(WriteBuffer<T> buffer) where T : unmanaged, IBufferElement;
}

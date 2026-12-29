// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using Roxy.Entities.Serialization;
using Roxy.Entities.Tests.Fixtures;
using Roxy.Entities.Tests.Serialization;
using static Roxy.Entities.Tests.Fixtures.TestBuffers;

namespace Roxy.Entities.Tests.Buffers;

[SuppressMessage("ReSharper", "AccessToDisposedClosure",
  Justification = "Every delegate runs before the method that creates it returns and disposes what it captures.")]
public sealed class BufferSnapshotTests {
  private const ulong OLD_LAYOUT = 0xA1;
  private const ulong NEW_LAYOUT = 0xB2;
  private const int MANY = 1500;

  [Theory]
  // The same room as in the source, none, more, and so much that every saved chunk is split.
  [InlineData(INLINE_ITEMS)]
  [InlineData(0)]
  [InlineData(8)]
  [InlineData(120)]
  public void Buffers_are_restored_whatever_fits_in_a_row_of_the_target(int inlineCapacity) {
    using var source = CreateBufferRuntime().CreateWorld();
    var entities = Populate(source);
    var snapshot = Save(source);

    var allocator = new TrackingNativeAllocator();
    using (var target = ItemRuntime(inlineCapacity).CreateWorld(allocator)) {
      WorldSnapshot.Read(target, snapshot);

      AssertPopulated(target, entities);
      if (inlineCapacity == 120) {
        Assert.True(target.GetStatistics().ChunkCount > source.GetStatistics().ChunkCount);
      }

      // Only what does not fit is outside, in memory of its exact size.
      var outside = Enumerable.Range(0, MANY).Select(ItemsOf).Where(count => count > inlineCapacity).ToArray();
      Assert.Equal(outside.Length, target.GetStatistics().BufferBlockCount);
      Assert.Equal(outside.Sum() * sizeof(int), target.GetStatistics().BufferBytes);

      // The World keeps working, and saves what it was given.
      using (var write = target.Write()) {
        write.GetBuffer<Item>(Rebind(entities[1], target)).AddRange(Items(40));
        write.GetBuffer<Item>(Rebind(entities[1], target)).Resize(ItemsOf(1));
      }

      target.ValidateInvariants();
      using var again = CreateBufferRuntime().CreateWorld();
      WorldSnapshot.Read(again, Save(target));
      AssertPopulated(again, entities);
    }

    Assert.Equal(0, allocator.ActiveBlocks);
  }

  [Fact]
  public void Saving_a_restored_World_gives_the_same_bytes() {
    // The change version of every column included. Only the identity of the World differs.
    const int SOURCE_ID_END = 16;
    using var source = CreateBufferRuntime().CreateWorld();
    Populate(source);
    var snapshot = Save(source);
    using var target = CreateBufferRuntime().CreateWorld();
    WorldSnapshot.Read(target, snapshot);

    Assert.Equal(source.ChangeVersion, target.ChangeVersion);
    Assert.Equal(snapshot[SOURCE_ID_END..], Save(target)[SOURCE_ID_END..]);
  }

  [Fact]
  public void The_same_contents_save_the_same_bytes_wherever_they_are() {
    // Addresses, spare room, and what a row held before are not part of a snapshot.
    using var tight = CreateBufferRuntime().CreateWorld();
    tight.AddBuffer(tight.Create(), Items(3));
    using var roomy = CreateBufferRuntime().CreateWorld();
    var entity = roomy.Create();
    roomy.AddBuffer(entity, Items(3));
    using (var commands = roomy.CreateCommandBuffer()) {
      commands.SetBuffer(entity, Items(90, 7));
      commands.SetBuffer(entity, Items(3));
      Assert.True(commands.Playback().Succeeded);
    }

    Assert.Equal(1, roomy.GetStatistics().BufferBlockCount);
    var expected = Save(tight);
    var actual = Save(roomy);
    Assert.Equal(expected.Length, actual.Length);
    Assert.True(IndexOf(actual, Items(3)) > 0);
    Assert.Equal(expected.AsSpan(LengthOffset(expected, 3), 16), actual.AsSpan(LengthOffset(actual, 3), 16));
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void Handles_inside_elements_name_the_target(bool withRemapper) {
    // One buffer inline, one outside, and one empty, which nothing is asked about.
    var runtime = CreateBuilder()
      .MapEntityReferences(static (ref Link link, EntityReferenceMap map) => link = new Link(map.Map(link.Target)))
      .Build();
    using var source = runtime.CreateWorld();
    Entity[] entities = [source.Create(), source.Create(), source.Create()];
    int[] lengths = [2, 40, 0];
    for (var index = 0; index < entities.Length; index++)
      source.AddBuffer(entities[index], Enumerable.Repeat(new Link(entities[index]), lengths[index]).ToArray());

    var remapper = new RecordingRemapper();
    using var target = runtime.CreateWorld();
    WorldSnapshot.Read(target, Save(source), new SnapshotOptions { EntityRemapper = withRemapper ? remapper : null });

    if (withRemapper) {
      Assert.Equal([(nameof(Link), 32, 2, 16, source.Id), (nameof(Link), 640, 40, 16, source.Id)], remapper.Calls);
    }

    using var read = target.Read();
    for (var index = 0; index < entities.Length; index++) {
      var entity = Rebind(entities[index], target);
      var links = read.GetBuffer<Link>(entity);
      Assert.Equal(lengths[index], links.Length);
      foreach (var link in links.AsReadOnlySpan()) Assert.Equal(entity, link.Target);
    }
  }

  [Fact]
  public void Handles_keep_naming_the_source_when_mapping_is_turned_off() {
    var runtime = CreateBuilder()
      .MapEntityReferences(static (ref Link link, EntityReferenceMap map) => link = new Link(map.Map(link.Target)))
      .Build();
    using var source = runtime.CreateWorld();
    var entity = source.Create();
    source.AddBuffer(entity, [new Link(entity)]);

    using var target = runtime.CreateWorld();
    WorldSnapshot.Read(target, Save(source), new SnapshotOptions { MapEntityReferences = false });

    using var read = target.Read();
    Assert.Equal(entity, read.GetBuffer<Link>(Rebind(entity, target))[0].Target);
  }

  [Theory]
  [InlineData(0)]
  [InlineData(INLINE_ITEMS)]
  [InlineData(200)]
  public void Every_element_of_an_older_version_is_converted(int inlineCapacity) {
    using var source = OldRuntime().CreateWorld();
    var entities = new Entity[MANY];
    for (var index = 0; index < MANY; index++) {
      entities[index] = source.Create();
      source.AddBuffer(entities[index],
        Enumerable.Range(index, ItemsOf(index)).Select(static value => new ItemV1((short)value)).ToArray());
      source.Add(entities[index], new Health(index));
    }

    using var target = new RuntimeBuilder().RegisterComponent<Health>(nameof(Health))
      .RegisterBuffer<Item>("Current", NEW_LAYOUT, inlineCapacity)
      .MigrateComponent<ItemV1, Item>("Items", OLD_LAYOUT).Build().CreateWorld();
    WorldSnapshot.Read(target, Save(source));

    AssertPopulated(target, entities);
    target.ValidateInvariants();
  }

  [Fact]
  public void Renamed_buffers_are_restored_and_dropped_ones_are_skipped() {
    using var source = CreateBufferRuntime().CreateWorld();
    var entities = Populate(source);
    var snapshot = Save(source);

    using var renamed = new RuntimeBuilder().RegisterComponent<Health>(nameof(Health))
      .RegisterBuffer<Item>("Goods", inlineCapacity: 100).RenameComponent<Item>(nameof(Item)).Build().CreateWorld();
    WorldSnapshot.Read(renamed, snapshot);
    AssertPopulated(renamed, entities);

    using var dropped = new RuntimeBuilder().RegisterComponent<Health>(nameof(Health))
      .DropComponent(nameof(Item)).Build().CreateWorld();
    WorldSnapshot.Read(dropped, snapshot);
    Assert.Equal((uint)MANY, dropped.EntityCount);
    Assert.Equal(0, dropped.GetStatistics().BufferBlockCount);
    using var read = dropped.Read();
    for (var index = 0; index < MANY; index++)
      Assert.Equal(index, read.Get<Health>(Rebind(entities[index], dropped)).Value);
  }

  [Fact]
  public void A_component_and_a_buffer_do_not_become_each_other() {
    // Both have the name and the size of the other.
    using var buffers = new RuntimeBuilder().RegisterBuffer<Item>("Value").Build().CreateWorld();
    buffers.AddBuffer(buffers.Create(), Items(2));
    using var values = new RuntimeBuilder().RegisterComponent<Health>("Value").Build().CreateWorld();
    values.Add(values.Create(), new Health(1));

    AssertRefused(new RuntimeBuilder().RegisterComponent<Health>("Value"), Save(buffers),
      "component 'Value'", "is not a buffer in the target runtime", "a buffer with elements of 4 bytes");
    AssertRefused(new RuntimeBuilder().RegisterBuffer<Item>("Value"), Save(values),
      "component 'Value'", "is a buffer in the target runtime", "saved as 4 bytes");
    AssertRefused(new RuntimeBuilder().RegisterBuffer<Outside>("Value"), Save(buffers), "a different size");
    AssertRefused(new RuntimeBuilder(), Save(buffers), "not registered", "a buffer with elements of 4 bytes");

    // Neither do a renamed or a converted one.
    AssertRefused(new RuntimeBuilder().RegisterComponent<Health>("Health").RenameComponent<Health>("Value"),
      Save(buffers), "fits none of the types");
    AssertRefused(new RuntimeBuilder().RegisterBuffer<Item>("Item").MigrateComponent<ValueV1, Item>("Value", 0),
      Save(values), "fits none of the types");
  }

  [Fact]
  public void A_component_of_an_older_format_does_not_become_a_buffer()
    => AssertRefused(new RuntimeBuilder().RegisterBuffer<Outside>("Position"),
      WorldSnapshotLayoutTests.Version1Snapshot.ToArray(), "is a buffer in the target runtime");

  [Fact]
  public void A_truncated_snapshot_is_refused_at_every_length_and_leaks_nothing() {
    var snapshot = SaveSmallWorld();
    foreach (var runtime in SmallTargets())
      for (var length = 0; length < snapshot.Length; length++) {
        var allocator = new TrackingNativeAllocator();
        var prefix = snapshot.AsMemory(0, length);
        using (var target = runtime.CreateWorld(allocator)) {
          Assert.Throws<InvalidDataException>(() => WorldSnapshot.Read(target, prefix.Span));
        }

        Assert.Equal(0, allocator.ActiveBlocks);
      }
  }

  [Fact]
  public void A_damaged_byte_never_fails_in_an_unexpected_way_and_leaks_nothing() {
    // Skips the header, whose slot count decides how much memory is asked for before anything else is read.
    const int HEADER_BYTES = 44;
    var snapshot = SaveSmallWorld();
    var refusals = 0;
    foreach (var runtime in SmallTargets())
      for (var index = HEADER_BYTES; index < snapshot.Length; index++)
        foreach (var mask in new byte[] { 0x01, 0x80, 0xFF }) {
          var damaged = (byte[])snapshot.Clone();
          damaged[index] ^= mask;
          var allocator = new TrackingNativeAllocator();
          using (var target = runtime.CreateWorld(allocator)) {
            try {
              WorldSnapshot.Read(target, damaged);
              target.ValidateInvariants();
            }
            catch (Exception exception) when (exception is InvalidDataException or InvalidOperationException) {
              refusals++;
            }
          }

          Assert.Equal(0, allocator.ActiveBlocks);
        }

    Assert.True(refusals > 0);
  }

  [Theory]
  [InlineData(-1)]
  [InlineData(int.MinValue)]
  [InlineData(int.MaxValue)]
  [InlineData(1000)]
  public void A_length_that_cannot_be_is_refused_before_any_memory_is_asked_for(int length) {
    using var source = CreateBufferRuntime().CreateWorld();
    source.AddBuffer(source.Create(), Items(3, 77));
    var snapshot = Save(source);
    MemoryMarshal.Write(snapshot.AsSpan(LengthOffset(snapshot, 3, 77)), in length);

    foreach (var runtime in new[] {
               CreateBufferRuntime(), new RuntimeBuilder().DropComponent(nameof(Item)).Build()
             }) {
      var allocator = new TrackingNativeAllocator();
      using var target = runtime.CreateWorld(allocator);
      Assert.Throws<InvalidDataException>(() => WorldSnapshot.Read(target, snapshot));
      // Only the chunk was allocated.
      Assert.Equal(1, allocator.AllocateCalls);
    }
  }

  [Fact]
  public void Memory_that_runs_out_leaks_nothing() {
    var snapshot = SaveSmallWorld();
    foreach (var runtime in SmallTargets()) {
      var complete = new TrackingNativeAllocator();
      using (var target = runtime.CreateWorld(complete)) {
        WorldSnapshot.Read(target, snapshot);
      }

      Assert.True(complete.AllocateCalls > 1);

      for (var allocations = 0; allocations < complete.AllocateCalls; allocations++) {
        var allocator = new TrackingNativeAllocator();
        using (var target = runtime.CreateWorld(allocator)) {
          allocator.FailAllocationAfter(allocations);
          Assert.Throws<OutOfMemoryException>(() => WorldSnapshot.Read(target, snapshot));
        }

        Assert.Equal(0, allocator.ActiveBlocks);
      }
    }
  }

  [Fact]
  public void Writing_again_allocates_no_managed_memory() {
    using var world = CreateBufferRuntime().CreateWorld();
    Populate(world);
    var writer = new ArrayBufferWriter<byte>(1 << 20);
    for (var iteration = 0; iteration < 64; iteration++) {
      writer.Clear();
      WorldSnapshot.Write(world, writer);
    }

    var before = AllocationMeasurement.Start();
    for (var iteration = 0; iteration < 32; iteration++) {
      writer.Clear();
      WorldSnapshot.Write(world, writer);
    }

    Assert.Equal(0L, GC.GetAllocatedBytesForCurrentThread() - before);
  }

  private static int ItemsOf(int index)
    => index % 11;

  private static Entity[] Populate(World world) {
    var entities = new Entity[MANY];
    for (var index = 0; index < MANY; index++) {
      entities[index] = world.Create();
      world.Add(entities[index], new Health(index));
      world.AddBuffer(entities[index], Items(ItemsOf(index), index));
    }

    return entities;
  }

  private static void AssertPopulated(World world, Entity[] entities) {
    Assert.Equal((uint)entities.Length, world.EntityCount);
    using var read = world.Read();
    for (var index = 0; index < entities.Length; index++) {
      var entity = Rebind(entities[index], world);
      Assert.Equal(index, read.Get<Health>(entity).Value);
      Assert.Equal(Items(ItemsOf(index), index), read.GetBuffer<Item>(entity).AsReadOnlySpan());
    }
  }

  private static Runtime ItemRuntime(int inlineCapacity)
    => new RuntimeBuilder().RegisterBuffer<Item>(nameof(Item), inlineCapacity: inlineCapacity)
      .RegisterComponent<Health>(nameof(Health)).Build();

  private static Runtime OldRuntime()
    => new RuntimeBuilder().RegisterBuffer<ItemV1>("Items", OLD_LAYOUT).RegisterComponent<Health>(nameof(Health))
      .Build();

  // A few entities with a buffer to convert and one to keep, some of whose elements are outside the chunk.
  private static byte[] SaveSmallWorld() {
    using var source = new RuntimeBuilder().RegisterBuffer<ItemV1>("Items", OLD_LAYOUT)
      .RegisterBuffer<Outside>(nameof(Outside)).Build().CreateWorld();
    foreach (var count in new[] { 0, 2, 6 }) {
      var entity = source.Create();
      source.AddBuffer(entity, Enumerable.Range(0, count).Select(static value => new ItemV1((short)value)).ToArray());
      source.AddBuffer(entity, [new Outside(count)]);
    }

    return Save(source);
  }

  private static Runtime[] SmallTargets()
    => [
      new RuntimeBuilder().RegisterBuffer<Item>("Items", NEW_LAYOUT, 3)
        .MigrateComponent<ItemV1, Item>("Items", OLD_LAYOUT)
        .RegisterBuffer<Outside>(nameof(Outside), inlineCapacity: 0).Build(),
      // Only one row fits in each chunk, and the other buffer is skipped.
      new RuntimeBuilder().RegisterBuffer<Item>("Items", NEW_LAYOUT, 3000)
        .MigrateComponent<ItemV1, Item>("Items", OLD_LAYOUT).DropComponent(nameof(Outside)).Build()
    ];

  private static void AssertRefused(RuntimeBuilder builder, byte[] snapshot, params string[] expected) {
    using var target = builder.Build().CreateWorld();
    var error = Assert.Throws<InvalidOperationException>(() => WorldSnapshot.Read(target, snapshot));
    foreach (var text in expected) Assert.Contains(text, error.Message, StringComparison.Ordinal);
  }

  private static byte[] Save(World world) {
    var writer = new ArrayBufferWriter<byte>();
    WorldSnapshot.Write(world, writer);
    return writer.WrittenSpan.ToArray();
  }

  private static int IndexOf(byte[] snapshot, Item[] items)
    => snapshot.AsSpan().IndexOf(MemoryMarshal.AsBytes(items.AsSpan()));

  // The length of a buffer that is the only one of its chunk comes right before its elements.
  private static int LengthOffset(byte[] snapshot, int count, int first = 0)
    => IndexOf(snapshot, Items(count, first)) - sizeof(int);

  private static Entity Rebind(Entity entity, World target) {
    var span = MemoryMarshal.CreateSpan(ref entity, 1);
    MemoryMarshal.Cast<Entity, ulong>(span)[0] = target.Id;
    return entity;
  }

  [BufferElement]
  private readonly record struct ItemV1(short Value) : IBufferElement, IMigratesTo<Item> {
    public Item Migrate()
      => new(Value);
  }

  private readonly record struct ValueV1(int Value) : IMigratesTo<Item> {
    public Item Migrate()
      => new(Value);
  }

  private sealed class RecordingRemapper : IEntityRemapper {
    internal List<(string Name, int Bytes, int Count, int Stride, ulong Source)> Calls { get; } = [];

    public void RemapComponent(string displayName, Span<byte> rawData, int count, int stride, ulong sourceWorldId,
      ulong targetWorldId)
      => Calls.Add((displayName, rawData.Length, count, stride, sourceWorldId));

    public void RemapResource(string displayName, Span<byte> rawData, ulong sourceWorldId, ulong targetWorldId)
      => throw new NotSupportedException();
  }
}

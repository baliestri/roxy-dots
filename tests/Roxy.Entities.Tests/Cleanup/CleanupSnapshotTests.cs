// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Buffers;
using Roxy.Entities.Serialization;
using Roxy.Entities.Tests.Fixtures;
using static Roxy.Entities.Tests.Fixtures.CleanupComponents;
using static Roxy.Entities.Tests.Fixtures.TestBuffers;

namespace Roxy.Entities.Tests.Cleanup;

public sealed class CleanupSnapshotTests {
  private const int MANY = 2500;

  [Fact]
  public void Entities_that_await_cleanup_are_restored_and_can_be_cleaned_up() {
    using var source = CreateCleanupRuntime().CreateWorld();
    var entities = Populate(source);
    var allocator = new TrackingNativeAllocator();
    using (var target = CreateCleanupRuntime().CreateWorld(allocator)) {
      WorldSnapshot.Read(target, Save(source));

      target.ValidateInvariants();
      Assert.Equal(source.EntityCount, target.EntityCount);
      Assert.Equal(source.GetStatistics().AwaitingCleanupCount, target.GetStatistics().AwaitingCleanupCount);
      for (var index = 0; index < entities.Length; index++) {
        var entity = Rebind(target, entities[index]);
        Assert.Equal(index % 2 == 0, target.IsAwaitingCleanup(entity));
        Assert.Equal(index % 2 != 0, target.Exists(entity));
        using var read = target.Read();
        Assert.Equal(new Body(index), read.Get<Body>(entity));
        Assert.Equal(Voices(index % 5), read.GetBuffer<Voice>(entity).AsReadOnlySpan());
        Assert.Equal(index % 3 == 0, read.Has<Tracked>(entity));
        Assert.Equal(index % 2 != 0, read.Has<Health>(entity));
      }

      foreach (var entity in entities) Release(target, Rebind(target, entity));
      target.ValidateInvariants();
      Assert.Equal((uint)MANY / 2, target.EntityCount);
      Assert.Equal(0u, target.GetStatistics().AwaitingCleanupCount);
      // Only the living entities still have the other buffer.
      Assert.Equal(Enumerable.Range(0, MANY).Count(static index => index % 2 != 0 && index % 7 > INLINE_ITEMS),
        target.GetStatistics().BufferBlockCount);
    }

    Assert.Equal(0, allocator.ActiveBlocks);
  }

  [Fact]
  public void Saving_a_restored_World_gives_the_same_bytes() {
    // Only the identity of the World differs.
    const int SOURCE_ID_END = 16;
    using var source = CreateCleanupRuntime().CreateWorld();
    Populate(source);
    var snapshot = Save(source);
    using var target = CreateCleanupRuntime().CreateWorld();
    WorldSnapshot.Read(target, snapshot);

    Assert.Equal(snapshot[SOURCE_ID_END..], Save(target)[SOURCE_ID_END..]);
  }

  [Fact]
  public void The_tag_is_saved_only_when_an_entity_has_it() {
    using var world = CreateCleanupRuntime().CreateWorld();
    var entity = world.Create();
    world.Add(entity, new Body(1));
    Assert.False(NamesTheTag(Save(world)));

    world.Destroy(entity);
    Assert.True(NamesTheTag(Save(world)));

    world.Remove<Body>(entity);
    Assert.False(NamesTheTag(Save(world)));

    static bool NamesTheTag(byte[] snapshot) {
      return snapshot.AsSpan().IndexOf("Roxy.Entities.AwaitingCleanup"u8) >= 0;
    }
  }

  [Fact]
  public void What_is_not_a_cleanup_component_in_the_target_leaves_with_its_data() {
    using var source = CreateCleanupRuntime().CreateWorld();
    var destroyed = CreateHolder(source, 7);
    var alive = CreateHolder(source, 8);
    source.Destroy(destroyed);

    // Same names and layouts, but only the sound is still to be cleaned up.
    using var target = new RuntimeBuilder().RegisterComponent<PlainBody>(nameof(Body))
      .RegisterComponent<Sound>(nameof(Sound)).RegisterBuffer<PlainVoice>(nameof(Voice)).Build().CreateWorld();
    WorldSnapshot.Read(target, Save(source));

    target.ValidateInvariants();
    var (dead, living) = (Rebind(target, destroyed), Rebind(target, alive));
    Assert.True(target.IsAwaitingCleanup(dead));
    using (var read = target.Read()) {
      Assert.Equal(new Sound(7), read.Get<Sound>(dead));
      Assert.False(read.Has<PlainBody>(dead));
      Assert.False(read.Has<PlainVoice>(dead));
      Assert.Equal(8, read.Get<PlainBody>(living).Handle);
      Assert.Equal(30, read.GetBuffer<PlainVoice>(living).Length);
      Assert.Equal(29, read.GetBuffer<PlainVoice>(living)[29].Handle);
    }

    target.Remove<Sound>(dead);
    Assert.False(target.IsAwaitingCleanup(dead));
    target.ValidateInvariants();
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void An_entity_with_nothing_left_to_clean_up_is_freed(bool dropped) {
    using var source = CreateCleanupRuntime().CreateWorld();
    var entities = new Entity[MANY];
    for (var index = 0; index < MANY; index++) entities[index] = CreateBody(source, index);
    for (var index = 0; index < MANY; index += 2) source.Destroy(entities[index]);

    var builder = new RuntimeBuilder();
    _ = dropped ? builder.DropComponent(nameof(Body)) : builder.RegisterComponent<PlainBody>(nameof(Body));
    var allocator = new TrackingNativeAllocator();
    using (var target = builder.Build().CreateWorld(allocator)) {
      WorldSnapshot.Read(target, Save(source));

      target.ValidateInvariants();
      Assert.Equal((uint)MANY / 2, target.EntityCount);
      Assert.Equal(0u, target.GetStatistics().AwaitingCleanupCount);
      for (var index = 0; index < MANY; index++) {
        Assert.Equal(index % 2 != 0, target.Exists(Rebind(target, entities[index])));
        Assert.False(target.IsAwaitingCleanup(Rebind(target, entities[index])));
      }

      // The slots are used again, and the old handles stay dead.
      for (var index = 0; index < MANY; index++) target.Create();
      Assert.Equal(source.GetStatistics().AllocatedSlots + MANY / 2, target.GetStatistics().AllocatedSlots);
      Assert.False(target.Exists(Rebind(target, entities[0])));
      target.ValidateInvariants();
      WorldSnapshot.Read(new RuntimeBuilder().RegisterComponent<PlainBody>(nameof(Body)).Build().CreateWorld(),
        Save(target));
    }

    Assert.Equal(0, allocator.ActiveBlocks);
  }

  [Fact]
  public void Renamed_and_converted_cleanup_components_are_still_to_be_cleaned_up() {
    using var source = CreateCleanupRuntime().CreateWorld();
    var entity = CreateBody(source, 7);
    source.Add(entity, new Sound(9));
    source.Destroy(entity);

    using var target = new RuntimeBuilder().RegisterComponent<RigidBody>("Rigid").RegisterComponent<Noise>("Noise")
      .MigrateComponent<OldBody, RigidBody>(nameof(Body), 0).RenameComponent<Noise>(nameof(Sound)).Build()
      .CreateWorld();
    WorldSnapshot.Read(target, Save(source));

    var restored = Rebind(target, entity);
    Assert.True(target.IsAwaitingCleanup(restored));
    using (var read = target.Read()) {
      Assert.Equal(700, read.Get<RigidBody>(restored).Handle);
      Assert.Equal(9, read.Get<Noise>(restored).Handle);
    }

    target.ValidateInvariants();
  }

  [Fact]
  public void A_truncated_snapshot_fails_and_leaks_nothing() {
    using var source = CreateCleanupRuntime().CreateWorld();
    source.Destroy(CreateHolder(source, 7));
    source.Destroy(CreateBody(source, 8));
    CreateHolder(source, 9);
    var snapshot = Save(source);

    for (var length = 0; length < snapshot.Length; length++) {
      var allocator = new TrackingNativeAllocator();
      using (var target = CreateCleanupRuntime().CreateWorld(allocator)) {
        var error = ReadError(target, snapshot, length);
        Assert.True(error is InvalidDataException or EndOfStreamException, $"Length {length}: {error}");
      }

      Assert.Equal(0, allocator.ActiveBlocks);
    }
  }

  [Fact]
  public void A_component_can_become_a_cleanup_component() {
    using var source = new RuntimeBuilder().RegisterComponent<PlainBody>(nameof(Body)).Build().CreateWorld();
    var entity = source.Create();
    source.Add(entity, new PlainBody(7));

    using var target = CreateCleanupRuntime().CreateWorld();
    WorldSnapshot.Read(target, Save(source));

    var restored = Rebind(target, entity);
    Assert.True(target.Exists(restored));
    target.Destroy(restored);
    Assert.True(target.IsAwaitingCleanup(restored));
  }

  private static Entity[] Populate(World world) {
    var entities = new Entity[MANY];
    for (var index = 0; index < MANY; index++) {
      entities[index] = CreateBody(world, index);
      world.Add(entities[index], new Health(index));
      world.AddBuffer(entities[index], Voices(index % 5));
      world.AddBuffer(entities[index], Items(index % 7));
      if (index % 3 == 0) {
        world.Add<Tracked>(entities[index]);
      }
    }

    for (var index = 0; index < MANY; index += 2) world.Destroy(entities[index]);
    return entities;
  }

  private static Entity CreateBody(World world, int handle) {
    var entity = world.Create();
    world.Add(entity, new Body(handle));
    return entity;
  }

  private static Entity CreateHolder(World world, int handle) {
    var entity = CreateBody(world, handle);
    world.Add(entity, new Sound(handle));
    world.AddBuffer(entity, Voices(30));
    return entity;
  }

  private static void Release(World world, Entity entity) {
    bool isTracked;
    using (var read = world.Read()) {
      isTracked = read.Has<Tracked>(entity);
    }

    if (isTracked) {
      world.Remove<Tracked>(entity);
    }

    world.Remove<Voice>(entity);
    world.Remove<Body>(entity);
  }

  private static Entity Rebind(World world, Entity entity)
    => new(world.Id, entity.Index, entity.Generation);

  private static Exception? ReadError(World world, byte[] snapshot, int length)
    => Record.Exception(() => WorldSnapshot.Read(world, snapshot.AsSpan(0, length)));

  private static byte[] Save(World world) {
    var writer = new ArrayBufferWriter<byte>();
    WorldSnapshot.Write(world, writer);
    return writer.WrittenSpan.ToArray();
  }

  [Component]
  private readonly record struct PlainBody(int Handle) : IComponent;

  [BufferElement]
  private readonly record struct PlainVoice(int Handle) : IBufferElement;

  [Component]
  private readonly record struct RigidBody(long Handle) : ICleanupComponent;

  [Component]
  private readonly record struct Noise(long Handle) : ICleanupComponent;

  private readonly record struct OldBody(int Handle) : IMigratesTo<RigidBody> {
    public RigidBody Migrate()
      => new(Handle * 100L);
  }
}

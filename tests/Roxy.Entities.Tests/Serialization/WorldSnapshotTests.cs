// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Buffers;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Roxy.Entities.Serialization;

namespace Roxy.Entities.Tests.Serialization;

public sealed class WorldSnapshotTests {
  [Fact]
  public void Round_trip_preserves_entities_generations_freelist_components_enableables_and_resources() {
    var runtime = CreateRuntime();
    using var source = runtime.CreateWorld();
    var (e0, e1, e2) = PopulateSourceWorld(source);

    using var stream = new MemoryStream();
    WorldSnapshot.Write(source, stream);
    stream.Position = 0;

    using var target = runtime.CreateWorld();
    WorldSnapshot.Read(target, stream);

    VerifyRestoredWorld(target, e0, e1, e2);

    var recycledInSource = source.Create();
    var recycledInTarget = target.Create();
    Assert.Equal(recycledInSource.Index, recycledInTarget.Index);
    Assert.Equal(recycledInSource.Generation, recycledInTarget.Generation);
    Assert.Equal(source.ChangeVersion, target.ChangeVersion);
  }

  [Fact]
  public void Cross_runtime_restore_succeeds_with_reversed_component_registration_order_and_optional_resources() {
    var firstRuntime = CreateRuntime();
    var secondRuntime = new RuntimeBuilder()
      .RegisterTag<Player>("Player")
      .RegisterTag<Visible>("Visible")
      .RegisterComponent<Stunned>("Stunned")
      .RegisterComponent<Velocity>("Velocity")
      .RegisterComponent<Position>("Position")
      .RegisterResource<SimConfig>("SimConfig")
      .Build();

    using var source = firstRuntime.CreateWorld();
    var entity = source.Create();
    source.Add(entity, new Position { X = 7, Y = 9 });
    source.Add(entity, new Velocity { Dx = 1, Dy = 2 });
    source.Add(entity, new Stunned { Frames = 12 });
    source.Add<Visible>(entity);
    using (var write = source.Write()) {
      write.SetEnabled<Visible>(entity, false);
    }

    source.SetResource(new SimConfig { Tick = 1234 });

    var buffer = new ArrayBufferWriter<byte>();
    WorldSnapshot.Write(source, buffer);

    using var target = secondRuntime.CreateWorld();
    WorldSnapshot.Read(target, buffer.WrittenSpan, new SnapshotOptions { IncludeResources = false });

    Assert.False(target.HasResource<SimConfig>());
    var targetEntity = Rebind(entity, target);
    using var read = target.Read();
    Assert.Equal(7, read.Get<Position>(targetEntity).X);
    Assert.Equal(2, read.Get<Velocity>(targetEntity).Dy);
    Assert.Equal(12, read.Get<Stunned>(targetEntity).Frames);
    Assert.True(read.IsEnabled<Stunned>(targetEntity));
    Assert.False(read.IsEnabled<Visible>(targetEntity));
  }

  [Fact]
  public void A_full_chunk_restores_when_another_registration_order_lowers_the_capacity() {
    // Bit columns follow the last data column without padding, so the capacity depends on which column is last.
    var wideLast = new RuntimeBuilder().RegisterComponent<Flag>("Flag").RegisterComponent<Charge>("Charge").Build();
    var narrowLast = new RuntimeBuilder().RegisterComponent<Charge>("Charge").RegisterComponent<Flag>("Flag").Build();
    using var source = narrowLast.CreateWorld();
    var entities = new Entity[648];
    for (var index = 0; index < entities.Length; index++) {
      var entity = entities[index] = source.Create();
      source.Add(entity, new Charge { Value = index });
      source.Add(entity, new Flag { Value = (byte)index });
      using var write = source.Write();
      write.SetEnabled<Charge>(entity, index % 3 == 0);
    }

    Assert.Equal(1, source.GetStatistics().ChunkCount);

    var buffer = new ArrayBufferWriter<byte>();
    WorldSnapshot.Write(source, buffer);
    using var target = wideLast.CreateWorld();
    WorldSnapshot.Read(target, buffer.WrittenSpan);

    Assert.Equal((uint)entities.Length, target.EntityCount);
    Assert.Equal(2, target.GetStatistics().ChunkCount);
    using var read = target.Read();
    for (var index = 0; index < entities.Length; index++) {
      var entity = Rebind(entities[index], target);
      Assert.Equal(index, read.Get<Charge>(entity).Value);
      Assert.Equal((byte)index, read.Get<Flag>(entity).Value);
      Assert.Equal(index % 3 == 0, read.IsEnabled<Charge>(entity));
      Assert.True(read.IsEnabled<Flag>(entity));
    }
  }

  [Fact]
  public void EntityRemapper_patches_entity_world_ids_in_components_and_resources() {
    var runtime = new RuntimeBuilder()
      .RegisterComponent<ParentLink>("ParentLink")
      .RegisterResource<LeaderLink>("LeaderLink")
      .Build();

    using var source = runtime.CreateWorld();
    var leader = source.Create();
    var child = source.Create();
    source.Add(child, new ParentLink { Target = leader });
    source.SetResource(new LeaderLink { Leader = leader });

    var buffer = new ArrayBufferWriter<byte>();
    WorldSnapshot.Write(source, buffer);

    using var target = runtime.CreateWorld();
    WorldSnapshot.Read(target, buffer.WrittenSpan, new SnapshotOptions {
      EntityRemapper = new LinkRemapper()
    });

    var restoredChild = Rebind(child, target);
    using var read = target.Read();
    var patchedParent = read.Get<ParentLink>(restoredChild).Target;
    var patchedLeader = read.Resource<LeaderLink>().Leader;

    Assert.Equal(target.Id, patchedParent.WorldId);
    Assert.True(target.Exists(patchedParent));
    Assert.Equal(patchedParent, patchedLeader);
  }

  [Fact]
  public void Read_rejects_non_empty_target_invalid_headers_and_incompatible_schemas() {
    var runtime = CreateRuntime();
    using var source = runtime.CreateWorld();
    var entity = source.Create();
    source.Add(entity, new Position { X = 1, Y = 2 });
    source.SetResource(new SimConfig { Tick = 5 });

    var buffer = new ArrayBufferWriter<byte>();
    WorldSnapshot.Write(source, buffer);
    var snapshot = buffer.WrittenSpan.ToArray();

    using (var nonEmpty = runtime.CreateWorld()) {
      var temp = nonEmpty.Create();
      nonEmpty.Destroy(temp);
      Assert.Throws<InvalidOperationException>(() => WorldSnapshot.Read(nonEmpty, snapshot));
    }

    using (var target = runtime.CreateWorld()) {
      Assert.Throws<InvalidDataException>(() => WorldSnapshot.Read(target, [0, 1, 2, 3]));
      var badVersion = (byte[])snapshot.Clone();
      badVersion[4] = 99;
      Assert.Throws<InvalidDataException>(() => WorldSnapshot.Read(target, badVersion));
      Assert.Throws<InvalidDataException>(() => WorldSnapshot.Read(target, snapshot.AsSpan(0, snapshot.Length - 2)));
    }

    var missingComponentRuntime = new RuntimeBuilder()
      .RegisterResource<SimConfig>("SimConfig")
      .Build();
    using (var missingTarget = missingComponentRuntime.CreateWorld()) {
      Assert.Throws<InvalidOperationException>(() => WorldSnapshot.Read(missingTarget, snapshot));
    }

    var mismatchedSizeRuntime = new RuntimeBuilder()
      .RegisterComponent<WidePosition>("Position")
      .RegisterResource<SimConfig>("SimConfig")
      .Build();
    var wideSample = new WidePosition { X = 1, Y = 2 };
    Assert.Equal(3L, wideSample.X + wideSample.Y);
    using (var mismatchTarget = mismatchedSizeRuntime.CreateWorld()) {
      Assert.Throws<InvalidOperationException>(() => WorldSnapshot.Read(mismatchTarget, snapshot));
    }
  }

  private static (Entity E0, Entity E1, Entity E2) PopulateSourceWorld(World source) {
    var e0 = source.Create();
    var e1 = source.Create();
    var e2 = source.Create();
    source.Add(e0, new Position { X = 10, Y = 20 });
    source.Add(e0, new Stunned { Frames = 3 });
    source.Add<Visible>(e0);
    using (var write = source.Write()) {
      write.SetEnabled<Stunned>(e0, false);
    }

    source.Add(e1, new Position { X = 30, Y = 40 });
    source.Add<Player>(e1);
    source.Add(e2, new Velocity { Dx = 5, Dy = -5 });
    source.Destroy(e1);

    source.SetResource(new SimConfig { Tick = 99 });
    source.SetResource(new UnregisteredScratch { Temp = 777 });
    using (var read = source.Read()) {
      Assert.Equal(777, read.Resource<UnregisteredScratch>().Temp);
    }

    return (e0, e1, e2);
  }

  private static void VerifyRestoredWorld(World target, Entity e0, Entity e1, Entity e2) {
    var targetE0 = Rebind(e0, target);
    var targetE1 = Rebind(e1, target);
    var targetE2 = Rebind(e2, target);

    Assert.Equal(2u, target.EntityCount);
    Assert.True(target.Exists(targetE0));
    Assert.False(target.Exists(targetE1));
    Assert.True(target.Exists(targetE2));
    Assert.True(target.HasResource<SimConfig>());
    Assert.False(target.HasResource<UnregisteredScratch>());

    using var read = target.Read();
    Assert.Equal(10, read.Get<Position>(targetE0).X);
    Assert.Equal(20, read.Get<Position>(targetE0).Y);
    Assert.Equal(3, read.Get<Stunned>(targetE0).Frames);
    Assert.False(read.IsEnabled<Stunned>(targetE0));
    Assert.True(read.Has<Visible>(targetE0));
    Assert.True(read.IsEnabled<Visible>(targetE0));
    Assert.Equal(5, read.Get<Velocity>(targetE2).Dx);
    Assert.Equal(-5, read.Get<Velocity>(targetE2).Dy);
    Assert.Equal(99, read.Resource<SimConfig>().Tick);
  }

  private static Runtime CreateRuntime()
    => new RuntimeBuilder()
      .RegisterComponent<Position>("Position")
      .RegisterComponent<Velocity>("Velocity")
      .RegisterComponent<Stunned>("Stunned")
      .RegisterTag<Visible>("Visible")
      .RegisterTag<Player>("Player")
      .RegisterResource<SimConfig>("SimConfig")
      .Build();

  private static Entity Rebind(Entity entity, World target) {
    var span = MemoryMarshal.CreateSpan(ref entity, 1);
    MemoryMarshal.Cast<Entity, ulong>(span)[0] = target.Id;
    return entity;
  }

  [StructLayout(LayoutKind.Sequential)]
  private struct Position : IComponent {
    public int X;
    public int Y;
  }

  [StructLayout(LayoutKind.Sequential)]
  private struct WidePosition : IComponent {
    public long X;
    public long Y;
  }

  [StructLayout(LayoutKind.Sequential)]
  private struct Velocity : IComponent {
    public int Dx;
    public int Dy;
  }

  private struct Stunned : IEnableableComponent {
    public int Frames;
  }

  private struct Visible : IEnableableComponent;

  private struct Flag : IEnableableComponent {
    public byte Value;
  }

  private struct Charge : IEnableableComponent {
    public long Value;
  }

  private struct Player : IComponent;

  private struct SimConfig {
    public int Tick;
  }

  private struct UnregisteredScratch {
    public int Temp;
  }

  private struct ParentLink : IComponent {
    public Entity Target;
  }

  private struct LeaderLink {
    public Entity Leader;
  }

  private sealed class LinkRemapper : IEntityRemapper {
    public void RemapComponent(string displayName, Span<byte> rawData, int count, int stride, ulong sourceWorldId,
      ulong targetWorldId) {
      if (!string.Equals(displayName, "ParentLink", StringComparison.Ordinal)) {
        return;
      }

      Assert.Equal(Unsafe.SizeOf<ParentLink>(), stride);
      var links = MemoryMarshal.Cast<byte, ParentLink>(rawData);
      for (var index = 0; index < count; index++)
        if (links[index].Target.WorldId == sourceWorldId) {
          links[index].Target = RebindWorldId(links[index].Target, targetWorldId);
        }
    }

    public void RemapResource(string displayName, Span<byte> rawData, ulong sourceWorldId, ulong targetWorldId) {
      if (!string.Equals(displayName, "LeaderLink", StringComparison.Ordinal)) {
        return;
      }

      ref var link = ref MemoryMarshal.AsRef<LeaderLink>(rawData);
      if (link.Leader.WorldId == sourceWorldId) {
        link.Leader = RebindWorldId(link.Leader, targetWorldId);
      }
    }

    private static Entity RebindWorldId(Entity entity, ulong targetWorldId) {
      var span = MemoryMarshal.CreateSpan(ref entity, 1);
      MemoryMarshal.Cast<Entity, ulong>(span)[0] = targetWorldId;
      return entity;
    }
  }
}

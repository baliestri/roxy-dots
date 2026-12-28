// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Buffers;
using System.Buffers.Binary;
using System.Runtime.InteropServices;
using Roxy.Entities.Serialization;

namespace Roxy.Entities.Tests.Serialization;

/// <summary>Restores handles through mappers registered for their types, with and without a remapper.</summary>
public sealed class EntityReferenceTests {
  [Fact]
  public void Mappers_make_components_and_resources_name_the_target_in_every_chunk() {
    // Enough rows for several chunks; each one refers to the entity created before it.
    const int COUNT = 3000;
    var runtime = CreateBuilder().Build();
    using var source = runtime.CreateWorld();
    var previous = source.Create();
    source.SetResource(new Leader { Entity = previous });
    for (var index = 0; index < COUNT; index++) {
      var entity = source.Create();
      source.Add(entity, new Link { Target = previous, Other = entity });
      previous = entity;
    }

    using var target = runtime.CreateWorld();
    WorldSnapshot.Read(target, Save(source));

    var rows = 0;
    var chunks = 0;
    using var read = target.Query().Read<Link>().Prepare().Read();
    foreach (var chunk in read) {
      chunks++;
      var links = chunk.Read<Link>();
      for (var row = 0; row < links.Length; row++) {
        rows++;
        Assert.Equal(chunk.Entities[row], links[row].Other);
        Assert.True(target.Exists(links[row].Target));
        Assert.Equal(links[row].Other.Index - 1, links[row].Target.Index);
      }
    }

    Assert.Equal(COUNT, rows);
    Assert.True(chunks > 1);
    Assert.True(target.Exists(ReadLeader(target)));
  }

  [Fact]
  public void Handles_that_name_no_living_entity_of_the_source_keep_naming_none() {
    var runtime = CreateBuilder().Build();
    using var other = runtime.CreateWorld();
    var foreign = other.Create();
    using var source = runtime.CreateWorld();
    var destroyed = source.Create();
    var holder = source.Create();
    source.Destroy(destroyed);
    var recycled = source.Create();
    Assert.Equal(destroyed.Index, recycled.Index);
    source.Add(holder, new Link { Target = destroyed, Other = foreign });
    source.SetResource(default(Leader));

    using var target = runtime.CreateWorld();
    WorldSnapshot.Read(target, Save(source));

    var link = ReadLink(target);
    Assert.Equal(target.Id, link.Target.WorldId);
    Assert.Equal(destroyed.Generation, link.Target.Generation);
    Assert.False(target.Exists(link.Target));
    Assert.Equal(foreign, link.Other);
    Assert.Equal(default, ReadLeader(target));
  }

  [Fact]
  public void Mapping_can_be_turned_off() {
    var runtime = CreateBuilder().Build();
    using var source = runtime.CreateWorld();
    var leader = Populate(source);

    using var target = runtime.CreateWorld();
    WorldSnapshot.Read(target, Save(source), new SnapshotOptions { MapEntityReferences = false });

    Assert.Equal(leader, ReadLink(target).Target);
    Assert.Equal(leader, ReadLeader(target));
  }

  [Fact]
  public void Remapper_sees_the_saved_bytes_and_mappers_finish_what_it_left() {
    var runtime = CreateBuilder().Build();
    using var source = runtime.CreateWorld();
    var leader = Populate(source);
    var remapper = new FirstHandleRemapper();

    using var target = runtime.CreateWorld();
    WorldSnapshot.Read(target, Save(source), new SnapshotOptions { EntityRemapper = remapper });

    Assert.Equal([leader.WorldId, leader.WorldId], remapper.Seen);
    var link = ReadLink(target);
    Assert.Equal(default, link.Target); // The remapper's decision stands.
    Assert.True(target.Exists(link.Other));
    Assert.Equal(default, ReadLeader(target));
  }

  [Fact]
  public void Mappers_can_come_before_the_type_repeat_and_name_unregistered_types() {
    var calls = new List<string>();
    var runtime = new RuntimeBuilder()
      .MapEntityReferences((ref Link link, EntityReferenceMap map) =>
      {
        calls.Add("first");
        link.Target = map.Map(link.Target);
      })
      .MapEntityReferences(static (ref Leader _, EntityReferenceMap _) => { })
      .RegisterComponent<Link>("Link")
      .MapEntityReferences((ref Link link, EntityReferenceMap map) =>
      {
        calls.Add("second");
        link.Target = map.Map(link.Target);
        link.Other = map.Map(link.Other);
      })
      .Build();
    using var source = runtime.CreateWorld();
    Populate(source);

    using var target = runtime.CreateWorld();
    WorldSnapshot.Read(target, Save(source));

    Assert.Equal(["first", "second"], calls, StringComparer.Ordinal);
    var link = ReadLink(target);
    Assert.True(target.Exists(link.Target));
    Assert.True(target.Exists(link.Other));
  }

  [Fact]
  public void Mapping_does_not_count_as_a_change() {
    var runtime = CreateBuilder().Build();
    using var source = runtime.CreateWorld();
    Populate(source);

    using var target = runtime.CreateWorld();
    WorldSnapshot.Read(target, Save(source));

    Assert.Equal(source.ChangeVersion, target.ChangeVersion);
    // The version of the only column ends a snapshot that has no resources.
    Assert.Equal(SaveWithoutResources(source)[^8..], SaveWithoutResources(target)[^8..]);
  }

  [Fact]
  public void Version_1_snapshots_are_mapped_too() {
    var runtime = CreateBuilder().Build();
    using var source = runtime.CreateWorld();
    Populate(source);
    var current = SaveWithoutResources(source);
    // Version 1 lacks the hash, which follows the 44-byte header, the name "Link" and the size, and what says that a
    // component is a buffer, which follows two other bytes.
    byte[] version1 = [.. current[..56], .. current[64..66], .. current[67..]];
    version1[4] = 1;

    using var target = runtime.CreateWorld();
    WorldSnapshot.Read(target, version1);

    Assert.True(target.Exists(ReadLink(target).Target));
  }

  [Fact]
  public void Null_mappers_and_closed_builders_are_rejected() {
    var builder = CreateBuilder();
    Assert.Throws<ArgumentNullException>(() => builder.MapEntityReferences<Link>(null!));
    builder.Build();
    Assert.Throws<InvalidOperationException>(()
      => builder.MapEntityReferences(static (ref Link _, EntityReferenceMap _) => { }));
  }

  private static RuntimeBuilder CreateBuilder()
    => new RuntimeBuilder()
      .RegisterComponent<Link>("Link")
      .RegisterResource<Leader>("Leader")
      .MapEntityReferences(static (ref Link link, EntityReferenceMap map) =>
      {
        link.Target = map.Map(link.Target);
        link.Other = map.Map(link.Other);
      })
      .MapEntityReferences(static (ref Leader leader, EntityReferenceMap map)
        => leader.Entity = map.Map(leader.Entity));

  private static Entity Populate(World world) {
    var leader = world.Create();
    var holder = world.Create();
    world.Add(holder, new Link { Target = leader, Other = holder });
    world.SetResource(new Leader { Entity = leader });
    return leader;
  }

  private static byte[] Save(World world) {
    var buffer = new ArrayBufferWriter<byte>();
    WorldSnapshot.Write(world, buffer);
    return buffer.WrittenSpan.ToArray();
  }

  private static byte[] SaveWithoutResources(World world) {
    var buffer = new ArrayBufferWriter<byte>();
    WorldSnapshot.Write(world, buffer, new SnapshotOptions { IncludeResources = false });
    return buffer.WrittenSpan.ToArray();
  }

  private static Link ReadLink(World world) {
    var result = default(Link);
    using var read = world.Query().Read<Link>().Prepare().Read();
    foreach (var chunk in read) result = chunk.Read<Link>()[0];
    return result;
  }

  private static Entity ReadLeader(World world) {
    using var read = world.Read();
    return read.Resource<Leader>().Entity;
  }

  [StructLayout(LayoutKind.Sequential)]
  private struct Link : IComponent {
    public Entity Target;
    public Entity Other;
  }

  private struct Leader {
    public Entity Entity;
  }

  /// <summary>Records the World each value named when it arrived, and clears its first handle.</summary>
  private sealed class FirstHandleRemapper : IEntityRemapper {
    internal List<ulong> Seen { get; } = [];

    public void RemapComponent(string displayName, Span<byte> rawData, int count, int stride, ulong sourceWorldId,
      ulong targetWorldId)
      => Clear(rawData);

    public void RemapResource(string displayName, Span<byte> rawData, ulong sourceWorldId, ulong targetWorldId)
      => Clear(rawData);

    private void Clear(Span<byte> value) {
      Seen.Add(BinaryPrimitives.ReadUInt64LittleEndian(value));
      MemoryMarshal.Write(value, default(Entity));
    }
  }
}

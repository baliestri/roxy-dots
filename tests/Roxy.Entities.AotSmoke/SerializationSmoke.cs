// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Buffers;
using System.Numerics;
using System.Runtime.InteropServices;
using Roxy.Entities.Serialization;
using static Roxy.Entities.AotSmoke.SmokeComponents;

namespace Roxy.Entities.AotSmoke;

internal static class SerializationSmoke {
  // The name a module gives the component: its type name, arguments included.
  private const string PARENT_NAME = "Roxy.Entities.AotSmoke.SmokeComponents.Value<Roxy.Entities.Entity>";

  internal static void Run() {
    var runtime = new RuntimeBuilder()
      .AddModule<SmokeModule>()
      .RegisterResource<TickResource>("TickResource")
      .Build();

    using var source = runtime.CreateWorld();
    var leader = source.Create();
    var discarded = source.Create();
    var follower = source.Create();

    source.Add(leader, new Position(new Vector3(10, 20, 0)));
    source.Add<Player>(leader);
    source.Destroy(discarded);

    source.Add(follower, new Position(new Vector3(30, 40, 0)));
    source.Add(follower, new Value<Entity>(leader));
    source.Add(follower, new Squad(leader));
    source.Add(follower, new Shield(5));
    using (var write = source.Write()) {
      write.SetEnabled<Shield>(follower, false);
    }

    source.SetResource(new TickResource { Value = 42 });
    source.SetResource(new Squad(leader));

    var buffer = new ArrayBufferWriter<byte>(1024);
    WorldSnapshot.Write(source, buffer);

    using var target = runtime.CreateWorld();
    WorldSnapshot.Read(target, buffer.WrittenSpan);
    Verify(source, target, follower);

    // A remapper written by hand does the same for the component it knows when nothing else maps it.
    using var remapped = runtime.CreateWorld();
    WorldSnapshot.Read(remapped, buffer.WrittenSpan, new SnapshotOptions {
      EntityRemapper = new ParentRemapper(),
      MapEntityReferences = false
    });
    using var read = remapped.Read();
    if (!remapped.Exists(read.Get<Value<Entity>>(Rebind(follower, remapped.Id)).Data)) {
      throw new InvalidOperationException("WorldSnapshot remapper check failed.");
    }
  }

  private static void Verify(World source, World target, Entity sourceFollower) {
    if (target.EntityCount != 2 ||
        !target.HasResource<TickResource>()) {
      throw new InvalidOperationException("WorldSnapshot entity or resource count check failed.");
    }

    var follower = Rebind(sourceFollower, target.Id);
    using (var read = target.Read()) {
      var parent = read.Get<Value<Entity>>(follower).Data;
      if (!target.Exists(parent) ||
          (int)read.Get<Position>(parent).Value.X != 10 ||
          read.IsEnabled<Shield>(follower) ||
          read.Resource<TickResource>().Value != 42 ||
          !read.Get<Squad>(follower).AllAre(parent) ||
          !read.Resource<Squad>().AllAre(parent)) {
        throw new InvalidOperationException("WorldSnapshot restored payload check failed.");
      }
    }

    var nextSource = source.Create();
    var nextTarget = target.Create();
    if (nextSource.Index != nextTarget.Index ||
        nextSource.Generation != nextTarget.Generation) {
      throw new InvalidOperationException("WorldSnapshot free-list restoration check failed.");
    }
  }

  private static Entity Rebind(Entity entity, ulong worldId) {
    var span = MemoryMarshal.CreateSpan(ref entity, 1);
    MemoryMarshal.Cast<Entity, ulong>(span)[0] = worldId;
    return entity;
  }

  private struct TickResource {
    public int Value;
  }

  private sealed class ParentRemapper : IEntityRemapper {
    public void RemapComponent(string displayName, Span<byte> rawData, int count, int stride, ulong sourceWorldId,
      ulong targetWorldId) {
      if (!string.Equals(displayName, PARENT_NAME, StringComparison.Ordinal)) {
        return;
      }

      var refs = MemoryMarshal.Cast<byte, Value<Entity>>(rawData);
      for (var index = 0; index < count; index++)
        if (refs[index].Data.WorldId == sourceWorldId) {
          refs[index].Data = Rebind(refs[index].Data, targetWorldId);
        }
    }

    public void RemapResource(string displayName, Span<byte> rawData, ulong sourceWorldId, ulong targetWorldId) { }
  }
}

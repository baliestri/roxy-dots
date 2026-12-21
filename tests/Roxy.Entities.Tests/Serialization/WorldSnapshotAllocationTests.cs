// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Buffers;
using System.Runtime.InteropServices;
using Roxy.Entities.Serialization;
using Roxy.Entities.Tests.Fixtures;

namespace Roxy.Entities.Tests.Serialization;

public sealed class WorldSnapshotAllocationTests {
  [Fact]
  public void Warm_snapshot_write_into_reusable_buffer_writer_allocates_nothing() {
    var runtime = new RuntimeBuilder()
      .RegisterComponent<Position>("Position")
      .RegisterComponent<Stunned>("Stunned")
      .RegisterTag<Player>("Player")
      .RegisterResource<SimState>("SimState")
      .Build();

    using var world = runtime.CreateWorld();
    Entity first = default;
    for (var index = 0; index < 32; index++) {
      var entity = world.Create();
      if (index == 0) {
        first = entity;
      }

      world.Add(entity, new Position { X = index, Y = index * 2 });
      if ((index & 1) == 0) {
        world.Add(entity, new Stunned { Frames = index });
      }
      else {
        world.Add<Player>(entity);
      }
    }

    world.SetResource(new SimState { Frame = 100 });
    using (var read = world.Read()) {
      Assert.Equal(100,
        read.Resource<SimState>().Frame + read.Get<Stunned>(first).Frames + read.Get<Position>(first).X +
        read.Get<Position>(first).Y);
    }

    var writer = new ArrayBufferWriter<byte>(8192);
    for (var iteration = 0; iteration < 64; iteration++) {
      writer.Clear();
      WorldSnapshot.Write(world, writer);
    }

    var before = AllocationMeasurement.Start();
    for (var iteration = 0; iteration < 32; iteration++) {
      writer.Clear();
      WorldSnapshot.Write(world, writer);
    }

    var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
    Assert.Equal(0L, allocated);
    Assert.True(writer.WrittenCount > 0);
  }

  [StructLayout(LayoutKind.Sequential)]
  private struct Position : IComponent {
    public int X;
    public int Y;
  }

  private struct Stunned : IEnableableComponent {
    public int Frames;
  }

  private struct Player : IComponent;

  private struct SimState {
    public int Frame;
  }
}

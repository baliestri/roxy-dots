// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Memory;
using Roxy.Entities.Tests.Fixtures;

namespace Roxy.Entities.Tests.Memory;

public sealed class ArenaAllocatorTests {
  [Fact]
  public void Allocate_aligns_addresses_grows_chunks_and_reuses_on_reset() {
    var tracking = new TrackingNativeAllocator();
    using var arena = new ArenaAllocator(256, tracking);

    var first = arena.Allocate(32, 16);
    var second = arena.Allocate(64, 64);
    var oversized = arena.Allocate(512, 32);

    Assert.Equal(0, first % 16);
    Assert.Equal(0, second % 64);
    Assert.Equal(0, oversized % 32);
    Assert.True(arena.UsedBytes >= 608);
    Assert.True(arena.ReservedBytes >= 768);

    var allocsBeforeReset = tracking.AllocateCalls;
    arena.Reset();
    Assert.Equal((nuint)0, arena.UsedBytes);

    var reused = arena.Allocate(32, 16);
    Assert.Equal(first, reused);
    Assert.Equal(allocsBeforeReset, tracking.AllocateCalls);
  }

  [Fact]
  public void Dispose_frees_all_backing_chunks_and_rejects_further_use() {
    var tracking = new TrackingNativeAllocator();
    var arena = new ArenaAllocator(128, tracking);

    _ = arena.Allocate(64, 16);
    _ = arena.Allocate(100, 16);
    Assert.Equal(2, tracking.ActiveBlocks);

    arena.Dispose();
    Assert.Equal(0, tracking.ActiveBlocks);
    Assert.Throws<ObjectDisposedException>(() => arena.Allocate(16, 16));
    Assert.Throws<ObjectDisposedException>(() => arena.Reset());
  }

  [Fact]
  public void Runtime_accepts_public_allocator_for_world() {
    using var arena = new ArenaAllocator(65536, NativeAllocators.Persistent);
    var runtime = new RuntimeBuilder().Build();
    using var world = runtime.CreateWorld(arena);

    var entity = world.Create();
    Assert.True(world.Exists(entity));
    Assert.True(arena.UsedBytes > 0);
  }
}

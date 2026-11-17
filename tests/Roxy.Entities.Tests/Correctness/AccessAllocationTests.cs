// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Tests.Fixtures;

namespace Roxy.Entities.Tests.Correctness;

public sealed class AccessAllocationTests {
  [Fact]
  public void Prepared_scoped_access_allocates_zero_managed_bytes() {
    var allocator = new TrackingNativeAllocator();
    try {
      using var world = CreateRuntime().CreateWorld(allocator);
      var entity = world.Create();
      world.Add<Health>(entity);
      for (var index = 0; index < 1000; index++) {
        using (var write = world.Write()) {
          write.Set(entity, new Health(index));
          write.Get<Health>(entity).Value = index;
          Assert.True(write.Has<Health>(entity));
        }

        using var read = world.Read();
        Assert.True(read.Has<Health>(entity));
        Assert.Equal(index, read.Get<Health>(entity).Value);
      }

      var before = GC.GetAllocatedBytesForCurrentThread();
      for (var index = 0; index < 1000; index++) {
        using var write = world.Write();
        write.Get<Health>(entity).Value = index;
      }

      var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
      Assert.Equal(0, allocated);
      using (var read = world.Read()) {
        Assert.Equal(999, read.Get<Health>(entity).Value);
      }

      world.ValidateInvariants();
    }
    finally {
      Assert.Equal(0, allocator.ActiveBlocks);
      Assert.Equal(allocator.AllocateCalls, allocator.FreeCalls);
    }
  }
}

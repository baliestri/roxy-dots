// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Collections;
using Roxy.Entities.Tests.Fixtures;

namespace Roxy.Entities.Tests.Collections;

public sealed class NativeListTests {
  [Fact]
  public void Add_resize_remove_and_copy_share_state_across_struct_copies() {
    using var list = new NativeList<int>(2);
    var copy = list;

    list.Add(10);
    list.Add(20);
    copy.AddRange([30, 40, 50]);

    Assert.Equal(5, list.Length);
    Assert.Equal(5, copy.Length);
    Assert.Equal([10, 20, 30, 40, 50], list.AsReadOnlySpan().ToArray());

    list.RemoveAtSwapBack(1);
    Assert.Equal([10, 50, 30, 40], list.AsReadOnlySpan().ToArray());

    list.RemoveAt(1);
    Assert.Equal([10, 30, 40], list.AsReadOnlySpan().ToArray());

    list.Resize(5);
    Assert.Equal([10, 30, 40, 0, 0], list.AsReadOnlySpan().ToArray());

    list.EnsureCapacity(8);
    Assert.True(list.Capacity >= 8);
    list.AsSpan()[0] = 100;
    Assert.Equal(100, list[0]);

    list.Clear();
    Assert.True(list.IsEmpty);
  }

  [Fact]
  public void Dispose_and_deferred_dispose_release_header_and_buffer() {
    using var pool = new WorkerPool(2);
    var tracking = new TrackingNativeAllocator();
    var list = new NativeList<int>(4, tracking);
    list.AddRange([1, 2, 3, 4, 5, 6]);

    var job = new IncrementJob { Items = list }.Schedule(pool);
    var disposed = list.Dispose(job);
    Assert.False(list.IsCreated);

    disposed.Complete();
    Assert.Equal(0, tracking.ActiveBlocks);
  }

  [Fact]
  public void Use_after_dispose_names_the_collection() {
    var list = new NativeList<int>(4);
    list.Dispose();

    var exception = Assert.Throws<ObjectDisposedException>(() => list.Add(1));
    Assert.Equal("NativeList", exception.ObjectName);
  }

  private struct IncrementJob : IJob {
    public NativeList<int> Items;

    public void Execute() {
      for (var index = 0; index < Items.Length; index++) Items[index]++;
    }
  }
}

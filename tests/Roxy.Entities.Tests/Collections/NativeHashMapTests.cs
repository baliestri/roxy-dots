// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Collections;
using Roxy.Entities.Tests.Fixtures;

namespace Roxy.Entities.Tests.Collections;

public sealed class NativeHashMapTests {
  [Fact]
  public void Add_update_remove_and_rehash_handle_tombstones_and_collisions() {
    using var map = new NativeHashMap<int, int>(4);

    for (var key = 0; key < 32; key++) Assert.True(map.TryAdd(key, key * 10));

    Assert.False(map.TryAdd(5, 999));
    Assert.Throws<ArgumentException>(() => map.Add(5, 999));
    Assert.Equal(32, map.Count);

    for (var key = 0; key < 16; key++) Assert.True(map.Remove(key));

    Assert.False(map.Remove(0));
    Assert.Equal(16, map.Count);

    map[5] = 555;
    Assert.True(map.TryGetValue(5, out var updated));
    Assert.Equal(555, updated);
    Assert.True(map.ContainsKey(25));
    Assert.False(map.ContainsKey(1));
    Assert.True(map.Capacity >= 4);
    Assert.Throws<KeyNotFoundException>(() => _ = map[1]);

    map.Clear();
    Assert.True(map.IsEmpty);
  }

  [Fact]
  public void Dispose_with_job_handle_frees_all_native_blocks() {
    using var pool = new WorkerPool(2);
    var tracking = new TrackingNativeAllocator();
    var map = new NativeHashMap<int, int>(4, tracking);
    for (var key = 0; key < 16; key++) map.Add(key, key);

    var result = new int[1];
    var job = new ReadJob { Map = map, Result = result }.Schedule(pool);
    var disposed = map.Dispose(job);
    Assert.False(map.IsCreated);

    disposed.Complete();
    Assert.Equal(10, result[0]);
    Assert.Equal(0, tracking.ActiveBlocks);
  }

  [Fact]
  public void Use_after_dispose_names_the_collection() {
    var map = new NativeHashMap<int, int>(4);
    map.Dispose();

    var exception = Assert.Throws<ObjectDisposedException>(() => map.TryAdd(1, 1));
    Assert.Equal("NativeHashMap", exception.ObjectName);
  }

  private struct ReadJob : IJob {
    public NativeHashMap<int, int> Map;
    public int[] Result;

    public void Execute() {
      if (Map.TryGetValue(10, out var value)) {
        Result[0] = value;
      }
    }
  }
}

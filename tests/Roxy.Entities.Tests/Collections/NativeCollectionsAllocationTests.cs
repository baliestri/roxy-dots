// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Collections;
using Roxy.Entities.Memory;
using Roxy.Entities.Tests.Fixtures;

namespace Roxy.Entities.Tests.Collections;

public sealed class NativeCollectionsAllocationTests {
  [Fact]
  public void Warm_arena_and_collections_with_deferred_dispose_allocate_nothing() {
    using var pool = new WorkerPool(2);
    using var arena = new ArenaAllocator(65536, NativeAllocators.Persistent);

    for (var iteration = 0; iteration < 16; iteration++) Exercise(pool, arena);

    var before = AllocationMeasurement.Start();
    for (var iteration = 0; iteration < 32; iteration++) Exercise(pool, arena);
    var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

    Assert.Equal(0L, allocated);
  }

  private static void Exercise(WorkerPool pool, ArenaAllocator arena) {
    arena.Reset();
    var array = new NativeArray<int>(64, arena);
    var list = new NativeList<int>(16, arena);
    var map = new NativeHashMap<int, int>(16, arena);
    var queue = new NativeQueue<int>(16, arena);

    var fill = new FillJob { Target = array }.Schedule(pool, array.Length, 16);
    fill.Complete();

    for (var index = 0; index < array.Length; index++) {
      list.Add(array[index]);
      map.Add(index, array[index]);
      queue.Enqueue(array[index]);
    }

    while (queue.TryDequeue(out var _)) {
    }

    var cleanup = JobHandle.CombineDependencies(
      array.Dispose(default),
      list.Dispose(default));
    cleanup.Complete();
    map.Dispose();
    queue.Dispose();
  }

  private struct FillJob : IJobParallelFor {
    public NativeArray<int> Target;

    public void Execute(int index)
      => Target[index] = index;
  }
}

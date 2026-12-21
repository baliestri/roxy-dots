// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Collections;
using Roxy.Entities.Memory;

namespace Roxy.Entities.AotSmoke;

internal static class CollectionsSmoke {
  internal static void Run() {
    using var pool = new WorkerPool(2);
    using var arena = new ArenaAllocator(16384, NativeAllocators.Persistent);
    var array = new NativeArray<int>(32, arena);
    var list = new NativeList<int>(8, arena);
    var map = new NativeHashMap<int, int>(8, arena);
    var queue = new NativeQueue<int>(8, arena);

    var job = new FillJob { Target = array }.Schedule(pool, array.Length, 8);
    job.Complete();

    for (var index = 0; index < array.Length; index++) {
      list.Add(array[index]);
      map.Add(index, array[index] * 2);
      queue.Enqueue(array[index]);
    }

    if (list.Length != 32 ||
        !map.TryGetValue(10, out var doubled) ||
        doubled != 20 ||
        queue.Dequeue() != 0) {
      throw new InvalidOperationException("Native collections smoke check failed.");
    }

    array.Dispose(default).Complete();
    list.Dispose();
    map.Dispose();
    queue.Dispose();
  }

  private struct FillJob : IJobParallelFor {
    public NativeArray<int> Target;

    public void Execute(int index)
      => Target[index] = index;
  }
}

// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Collections;
using Roxy.Entities.Tests.Fixtures;

namespace Roxy.Entities.Tests.Collections;

public sealed class NativeArrayTests {
  [Fact]
  public void Create_read_write_copy_and_clear_work_across_spans() {
    using var array = new NativeArray<int>(4);
    Assert.True(array.IsCreated);
    Assert.Equal(4, array.Length);
    Assert.Equal([0, 0, 0, 0], array.AsReadOnlySpan().ToArray());

    array[1] = 20;
    array.CopyFrom([1, 2, 3, 4]);
    var destination = new int[4];
    array.CopyTo(destination);
    Assert.Equal([1, 2, 3, 4], destination);

    array.Clear();
    Assert.Equal([0, 0, 0, 0], array.AsSpan().ToArray());
  }

  [Fact]
  public void Zero_length_array_is_created_without_native_allocation() {
    var tracking = new TrackingNativeAllocator();
    var array = new NativeArray<int>(0, tracking);

    Assert.True(array.IsCreated);
    Assert.Equal(0, array.Length);
    Assert.Equal(0, tracking.AllocateCalls);
    Assert.Equal(0, array.AsSpan().Length);

    array.Dispose();
    Assert.False(array.IsCreated);
    Assert.Throws<ObjectDisposedException>(() => array.AsSpan());
  }

  [Fact]
  public void Dispose_with_job_handle_frees_only_after_dependency_completes() {
    using var pool = new WorkerPool(2);
    var tracking = new TrackingNativeAllocator();
    var array = new NativeArray<int>(64, tracking);

    var writeJob = new FillJob { Target = array }.Schedule(pool, array.Length, 16);
    var disposeHandle = array.Dispose(writeJob);

    Assert.False(array.IsCreated);
    disposeHandle.Complete();
    Assert.Equal(0, tracking.ActiveBlocks);
  }

  [Fact]
  public void Use_after_dispose_names_the_collection() {
    var array = new NativeArray<int>(4);
    array.Dispose();

    var exception = Assert.Throws<ObjectDisposedException>(() => array.AsSpan());
    Assert.Equal("NativeArray", exception.ObjectName);
  }

  private struct FillJob : IJobParallelFor {
    public NativeArray<int> Target;

    public void Execute(int index)
      => Target[index] = index * 2;
  }
}

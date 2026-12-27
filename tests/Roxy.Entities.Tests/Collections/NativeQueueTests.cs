// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Collections;
using Roxy.Entities.Tests.Fixtures;

namespace Roxy.Entities.Tests.Collections;

public sealed class NativeQueueTests {
  [Fact]
  public void Enqueue_wrap_around_grow_and_dequeue_preserve_fifo_order() {
    using var queue = new NativeQueue<int>(4);
    Assert.True(queue.IsEmpty);
    Assert.False(queue.TryDequeue(out var _));
    Assert.False(queue.TryPeek(out var _));
    Assert.Throws<InvalidOperationException>(() => queue.Dequeue());

    queue.Enqueue(1);
    queue.Enqueue(2);
    queue.Enqueue(3);
    Assert.Equal(1, queue.Dequeue());
    Assert.Equal(2, queue.Dequeue());

    for (var value = 4; value <= 12; value++) queue.Enqueue(value);

    Assert.True(queue.TryPeek(out var head));
    Assert.Equal(3, head);
    Assert.Equal(10, queue.Count);

    for (var expected = 3; expected <= 12; expected++) Assert.Equal(expected, queue.Dequeue());

    queue.Enqueue(99);
    queue.Clear();
    Assert.True(queue.IsEmpty);
  }

  [Fact]
  public void Dispose_with_job_handle_frees_buffer_and_header() {
    using var pool = new WorkerPool(2);
    var tracking = new TrackingNativeAllocator();
    var queue = new NativeQueue<int>(4, tracking);
    queue.Enqueue(42);

    var job = new DrainJob { Queue = queue, Sum = new int[1] }.Schedule(pool);
    var disposed = queue.Dispose(job);
    Assert.False(queue.IsCreated);

    disposed.Complete();
    Assert.Equal(0, tracking.ActiveBlocks);
  }

  [Fact]
  public void Use_after_dispose_names_the_collection() {
    var queue = new NativeQueue<int>(4);
    queue.Dispose();

    var exception = Assert.Throws<ObjectDisposedException>(() => queue.Enqueue(1));
    Assert.Equal("NativeQueue", exception.ObjectName);
  }

  private struct DrainJob : IJob {
    public NativeQueue<int> Queue;
    public int[] Sum;

    public void Execute() {
      while (Queue.TryDequeue(out var item)) Sum[0] += item;
    }
  }
}

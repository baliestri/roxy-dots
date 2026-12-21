// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.CompilerServices;
using Roxy.Entities.Tests.Fixtures;

namespace Roxy.Entities.Tests.Correctness;

public sealed class AllocationMeasurementTests {
  [Fact]
  public void Prepared_empty_interval_reports_zero_allocated_bytes() {
    Thread.SpinWait(1000);
    var before = AllocationMeasurement.Start();
    Thread.SpinWait(1000);
    var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
    Assert.Equal(0, allocated);
  }

  [Fact]
  public void Prepared_interval_still_detects_a_heap_allocation() {
    GC.KeepAlive(AllocateHeapObject());
    var before = AllocationMeasurement.Start();
    var value = AllocateHeapObject();
    var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
    GC.KeepAlive(value);
    Assert.True(allocated > 0);
  }

  [MethodImpl(MethodImplOptions.NoInlining)]
  private static byte[] AllocateHeapObject()
    => new byte[37];
}

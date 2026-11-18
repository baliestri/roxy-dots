// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.CodeAnalysis.Tests.Harness;

internal static class AllocationMeasurement {
  internal static long Start() {
    // Retire unused allocation-context bytes outside the snapshot to avoid BGC overcounting on .NET 10.0.14.
    // https://github.com/dotnet/runtime/issues/134724 — test-only preparation does not prevent future GCs.
    GC.Collect(2, GCCollectionMode.Forced, true, false);
    return GC.GetAllocatedBytesForCurrentThread();
  }
}

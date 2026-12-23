// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Xunit.Sdk;
using Xunit.v3;

// AllocationMeasurement relies on per-thread GC.GetAllocatedBytesForCurrentThread() after GC.Collect(2).
// Running test classes in parallel lets other threads trigger a GC mid-measurement (dotnet/runtime#134724).
[assembly: Parallelization(Mode = ParallelMode.None)]

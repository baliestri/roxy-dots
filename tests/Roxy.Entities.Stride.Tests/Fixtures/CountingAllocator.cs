// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Memory;

namespace Roxy.Entities.Stride.Tests.Fixtures;

/// <summary>Counts live blocks, and can fail the next allocation the way a full machine does.</summary>
internal sealed class CountingAllocator : INativeAllocator {
  internal int ActiveBlocks { get; private set; }

  internal bool FailNext { get; set; }

  public nint Allocate(nuint bytes, nuint alignment) {
    if (FailNext) {
      FailNext = false;
      return 0;
    }

    ActiveBlocks++;
    return NativeAllocators.Persistent.Allocate(bytes, alignment);
  }

  public void Free(nint address) {
    ActiveBlocks--;
    NativeAllocators.Persistent.Free(address);
  }
}

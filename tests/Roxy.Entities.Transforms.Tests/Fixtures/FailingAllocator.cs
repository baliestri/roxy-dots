// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Memory;

namespace Roxy.Entities.Transforms.Tests.Fixtures;

/// <summary>Runs out of memory once, after a number of allocations.</summary>
internal sealed class FailingAllocator : INativeAllocator {
  private int _remaining = -1;

  internal bool HasFailed => _remaining == -1;

  public nint Allocate(nuint bytes, nuint alignment)
    => _remaining >= 0 && _remaining-- == 0 ? 0 : NativeAllocators.Persistent.Allocate(bytes, alignment);

  public void Free(nint address)
    => NativeAllocators.Persistent.Free(address);

  internal void FailAfter(int allocations)
    => _remaining = allocations;
}

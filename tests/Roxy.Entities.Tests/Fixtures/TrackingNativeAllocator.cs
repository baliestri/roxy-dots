// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Memory;

namespace Roxy.Entities.Tests.Fixtures;

internal sealed class TrackingNativeAllocator : INativeAllocator {
  private readonly HashSet<nint> _addresses = [];
  private bool _failNextAllocation;

  internal int ActiveBlocks => _addresses.Count;

  internal int AllocateCalls { get; private set; }

  internal int FreeCalls { get; private set; }

  public nint Allocate(nuint bytes, nuint alignment) {
    AllocateCalls++;
    if (_failNextAllocation) {
      _failNextAllocation = false;
      return 0;
    }

    var address = AlignedNativeAllocator.Shared.Allocate(bytes, alignment);
    if (address != 0) {
      try {
        _addresses.Add(address);
      }
      catch {
        // Tracking metadata must not leak a native allocation if HashSet growth fails.
        AlignedNativeAllocator.Shared.Free(address);
        throw;
      }
    }

    return address;
  }

  public void Free(nint address) {
    if (!_addresses.Remove(address)) {
      throw new InvalidOperationException("Address is not an active allocation of this allocator.");
    }

    AlignedNativeAllocator.Shared.Free(address);
    FreeCalls++;
  }

  internal void FailNextAllocation()
    => _failNextAllocation = true;
}

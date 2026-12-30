// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Memory;

namespace Roxy.Entities.Tests.Fixtures;

internal sealed unsafe class TrackingNativeAllocator : INativeAllocator {
  private readonly Dictionary<nint, nuint> _addresses = [];
  private int _allocationsUntilFailure = -1;

  internal int ActiveBlocks => _addresses.Count;

  internal int AllocateCalls { get; private set; }

  internal int FreeCalls { get; private set; }

  public nint Allocate(nuint bytes, nuint alignment) {
    AllocateCalls++;
    if (_allocationsUntilFailure >= 0 &&
        _allocationsUntilFailure-- == 0) {
      return 0;
    }

    var address = AlignedNativeAllocator.Shared.Allocate(bytes, alignment);
    if (address != 0) {
      try {
        _addresses.Add(address, bytes);
      }
      catch {
        // Tracking metadata must not leak a native allocation if its growth fails.
        AlignedNativeAllocator.Shared.Free(address);
        throw;
      }
    }

    return address;
  }

  public void Free(nint address) {
    if (!_addresses.Remove(address, out var bytes)) {
      throw new InvalidOperationException("Address is not an active allocation of this allocator.");
    }

    // Whatever still reads the block gets bytes no test writes.
    new Span<byte>((void*)address, checked((int)bytes)).Fill(0xDD);
    AlignedNativeAllocator.Shared.Free(address);
    FreeCalls++;
  }

  internal void FailNextAllocation()
    => FailAllocationAfter(0);

  /// <summary>Lets this many allocations succeed, and then fails one.</summary>
  internal void FailAllocationAfter(int allocations)
    => _allocationsUntilFailure = allocations;
}

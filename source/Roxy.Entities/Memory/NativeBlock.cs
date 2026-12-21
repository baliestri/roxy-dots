// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Numerics;

namespace Roxy.Entities.Memory;

// Explicit, single-owner lifetime; concurrent access and disposal are not supported.
internal sealed class NativeBlock : IDisposable {
  private readonly INativeAllocator _allocator;
  private nint _address;

  private NativeBlock(INativeAllocator allocator, nuint byteCount) {
    _allocator = allocator;
    ByteCount = byteCount;
  }

  internal nint Address {
    get
    {
      ObjectDisposedException.ThrowIf(IsDisposed, this);
      return _address;
    }
  }

  internal nuint ByteCount { get; }

  internal bool IsDisposed => _address == 0;

  public void Dispose() {
    var address = _address;
    _address = 0;
    if (address != 0) {
      _allocator.Free(address);
    }
  }

  internal static NativeBlock Allocate(INativeAllocator allocator, nuint byteCount, nuint alignment) {
    ArgumentNullException.ThrowIfNull(allocator);
    ArgumentOutOfRangeException.ThrowIfZero(byteCount);
    if (!BitOperations.IsPow2(alignment)) {
      throw new ArgumentOutOfRangeException(nameof(alignment), alignment, "Alignment must be a nonzero power of two.");
    }

    // Allocate the managed owner first: no managed allocation may lose a returned native address.
    var block = new NativeBlock(allocator, byteCount);
    var address = allocator.Allocate(byteCount, alignment);
    if (address == 0) {
#pragma warning disable MA0012 // A null native allocation must preserve the allocation-failure contract.
      throw new OutOfMemoryException("Native allocation failed.");
#pragma warning restore MA0012
    }

    block._address = address;
    return block;
  }
}

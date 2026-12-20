// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.Memory;

/// <summary>Provides aligned unmanaged memory allocation and deallocation.</summary>
public interface INativeAllocator {
  /// <summary>Allocates at least <paramref name="bytes" /> bytes aligned to <paramref name="alignment" />.</summary>
  nint Allocate(nuint bytes, nuint alignment);

  /// <summary>Releases a block previously returned by <see cref="Allocate" />.</summary>
  void Free(nint address);
}

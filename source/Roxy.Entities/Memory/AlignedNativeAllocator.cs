// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.InteropServices;

namespace Roxy.Entities.Memory;

internal sealed class AlignedNativeAllocator : INativeAllocator {
  private AlignedNativeAllocator() { }

  internal static AlignedNativeAllocator Shared { get; } = new();

  public unsafe nint Allocate(nuint bytes, nuint alignment)
    => (nint)NativeMemory.AlignedAlloc(bytes, alignment);

  public unsafe void Free(nint address)
    => NativeMemory.AlignedFree((void*)address);
}

// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Roxy.Entities.Memory;

internal static class NativeMemoryHelper {
  internal static nuint AlignmentOf<T>() where T : unmanaged {
    var size = (uint)Math.Max(Unsafe.SizeOf<T>(), IntPtr.Size);
    var rounded = BitOperations.RoundUpToPowerOf2(Math.Min(size, 64u));
    return Math.Max((nuint)16, rounded);
  }

  internal static unsafe void* AllocateOrThrow(INativeAllocator allocator, nuint bytes, nuint alignment, bool clear) {
    var address = allocator.Allocate(bytes, alignment);
    if (address == 0) {
#pragma warning disable MA0012 // A null native allocation must preserve the allocation-failure contract.
      throw new OutOfMemoryException("Native allocation failed.");
#pragma warning restore MA0012
    }

    if (clear) {
      NativeMemory.Clear((void*)address, bytes);
    }

    return (void*)address;
  }

  // Not ObjectDisposedException.ThrowIf: it takes an object or a Type, so a name is reported as System.String, and
  // on .NET 10 compiling a caller of the Type overload allocates on the calling thread.
  [DoesNotReturn]
  [MethodImpl(MethodImplOptions.NoInlining)]
  internal static void ThrowDisposed(string collection)
    => throw new ObjectDisposedException(collection);

  internal static JobHandle ScheduleFree(INativeAllocator allocator, nint address, JobHandle dependency) {
    if (address == 0) {
      return dependency;
    }

    if (dependency.IsCompleted ||
        dependency.Pool is null) {
      dependency.Complete();
      allocator.Free(address);
      return default;
    }

    return new FreeOneJob { Allocator = allocator, Address = address }.Schedule(dependency.Pool, dependency);
  }

  internal static JobHandle ScheduleFreeTwo(INativeAllocator allocator, nint first, nint second, JobHandle dependency) {
    if (dependency.IsCompleted ||
        dependency.Pool is null) {
      dependency.Complete();
      if (first != 0) {
        allocator.Free(first);
      }

      if (second != 0) {
        allocator.Free(second);
      }

      return default;
    }

    return new FreeTwoJob { Allocator = allocator, First = first, Second = second }
      .Schedule(dependency.Pool, dependency);
  }

  [StructLayout(LayoutKind.Auto)]
  private struct FreeOneJob : IJob {
    public INativeAllocator Allocator;
    public nint Address;

    public void Execute()
      => Allocator.Free(Address);
  }

  [StructLayout(LayoutKind.Auto)]
  private struct FreeTwoJob : IJob {
    public INativeAllocator Allocator;
    public nint First;
    public nint Second;

    public void Execute() {
      if (First != 0) {
        Allocator.Free(First);
      }

      if (Second != 0) {
        Allocator.Free(Second);
      }
    }
  }
}

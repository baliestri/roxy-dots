// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Roxy.Entities.Memory;

namespace Roxy.Entities.Collections;

/// <summary>Fixed-length unmanaged array backed by an <see cref="INativeAllocator" />.</summary>
[StructLayout(LayoutKind.Auto)]
public unsafe struct NativeArray<T> : IDisposable where T : unmanaged {
  private INativeAllocator? _allocator;
  private int _length;
  private T* _pointer;

  /// <summary>Allocates a native array of <paramref name="length" /> elements.</summary>
  public NativeArray(int length, INativeAllocator? allocator = null, bool clear = true) {
    ArgumentOutOfRangeException.ThrowIfNegative(length);
    _allocator = allocator ?? NativeAllocators.Persistent;
    _length = length;
    if (length == 0) {
      _pointer = null;
      return;
    }

    var bytes = checked((nuint)length * (nuint)Unsafe.SizeOf<T>());
    _pointer = (T*)NativeMemoryHelper.AllocateOrThrow(_allocator, bytes, NativeMemoryHelper.AlignmentOf<T>(), clear);
  }

  /// <summary>Gets the number of elements in the array.</summary>
  public readonly int Length => _length;

  /// <summary>Gets whether the array has been initialized and has not been disposed.</summary>
  public readonly bool IsCreated => _allocator is not null;

  /// <summary>Gets a reference to the element at <paramref name="index" />.</summary>
  public readonly ref T this[int index] {
    get
    {
      ThrowIfDisposed();
      ArgumentOutOfRangeException.ThrowIfNegative(index);
      ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _length);
      return ref _pointer[index];
    }
  }

  /// <summary>Returns a writable <see cref="Span{T}" /> over the array.</summary>
  public readonly Span<T> AsSpan() {
    ThrowIfDisposed();
    return _length == 0 ? Span<T>.Empty : new Span<T>(_pointer, _length);
  }

  /// <summary>Returns a read-only <see cref="ReadOnlySpan{T}" /> over the array.</summary>
  public readonly ReadOnlySpan<T> AsReadOnlySpan() {
    ThrowIfDisposed();
    return _length == 0 ? ReadOnlySpan<T>.Empty : new ReadOnlySpan<T>(_pointer, _length);
  }

  /// <summary>Zeroes all elements in the array.</summary>
  public readonly void Clear()
    => AsSpan().Clear();

  /// <summary>Copies elements from <paramref name="source" /> into this array.</summary>
  public readonly void CopyFrom(ReadOnlySpan<T> source)
    => source.CopyTo(AsSpan());

  /// <summary>Copies elements from this array into <paramref name="destination" />.</summary>
  public readonly void CopyTo(Span<T> destination)
    => AsReadOnlySpan().CopyTo(destination);

  /// <summary>Releases the native buffer immediately.</summary>
  public void Dispose() {
    var allocator = _allocator;
    var pointer = _pointer;
    _allocator = null;
    _pointer = null;
    _length = 0;

    if (allocator is not null && pointer is not null) {
      allocator.Free((nint)pointer);
    }
  }

  /// <summary>Schedules disposal of the native buffer after <paramref name="dependency" /> completes.</summary>
  public JobHandle Dispose(JobHandle dependency) {
    var allocator = _allocator;
    var pointer = _pointer;
    _allocator = null;
    _pointer = null;
    _length = 0;

    if (allocator is null) {
      return dependency;
    }

    return NativeMemoryHelper.ScheduleFree(allocator, (nint)pointer, dependency);
  }

  private readonly void ThrowIfDisposed()
    => ObjectDisposedException.ThrowIf(_allocator is null, nameof(NativeArray<T>));
}

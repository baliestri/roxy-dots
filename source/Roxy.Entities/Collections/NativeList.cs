// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Roxy.Entities.Memory;

namespace Roxy.Entities.Collections;

/// <summary>Resizable unmanaged list backed by an <see cref="INativeAllocator" />.</summary>
[StructLayout(LayoutKind.Auto)]
public unsafe struct NativeList<T> : IDisposable where T : unmanaged {
  private INativeAllocator? _allocator;
  private Header* _header;

  /// <summary>Initializes a native list with optional initial capacity.</summary>
  public NativeList(int initialCapacity = 0, INativeAllocator? allocator = null) {
    ArgumentOutOfRangeException.ThrowIfNegative(initialCapacity);
    _allocator = allocator ?? NativeAllocators.Persistent;
    _header = (Header*)NativeMemoryHelper.AllocateOrThrow(
      _allocator,
      (nuint)Unsafe.SizeOf<Header>(),
      NativeMemoryHelper.AlignmentOf<Header>(),
      clear: true);

    if (initialCapacity > 0) {
      EnsureCapacity(initialCapacity);
    }
  }

  /// <summary>Gets the number of elements in the list.</summary>
  public readonly int Length {
    get
    {
      ThrowIfDisposed();
      return _header->Length;
    }
  }

  /// <summary>Gets the current allocated capacity in elements.</summary>
  public readonly int Capacity {
    get
    {
      ThrowIfDisposed();
      return _header->Capacity;
    }
  }

  /// <summary>Gets whether the list is initialized and has not been disposed.</summary>
  public readonly bool IsCreated => _allocator is not null && _header is not null;

  /// <summary>Gets whether the list contains zero elements.</summary>
  public readonly bool IsEmpty => Length == 0;

  /// <summary>Gets a reference to the element at <paramref name="index" />.</summary>
  public readonly ref T this[int index] {
    get
    {
      ThrowIfDisposed();
      ArgumentOutOfRangeException.ThrowIfNegative(index);
      ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _header->Length);
      return ref _header->Items[index];
    }
  }

  /// <summary>Appends <paramref name="item" /> to the end of the list.</summary>
  public readonly void Add(in T item) {
    ThrowIfDisposed();
    if (_header->Length == _header->Capacity) {
      EnsureCapacity(Math.Max(4, _header->Capacity * 2));
    }

    _header->Items[_header->Length++] = item;
  }

  /// <summary>Appends all elements from <paramref name="items" /> to the list.</summary>
  public readonly void AddRange(ReadOnlySpan<T> items) {
    ThrowIfDisposed();
    if (items.IsEmpty) {
      return;
    }

    EnsureCapacity(_header->Length + items.Length);
    items.CopyTo(new Span<T>(_header->Items + _header->Length, items.Length));
    _header->Length += items.Length;
  }

  /// <summary>Removes the element at <paramref name="index" />, shifting subsequent elements left.</summary>
  public readonly void RemoveAt(int index) {
    ThrowIfDisposed();
    ArgumentOutOfRangeException.ThrowIfNegative(index);
    ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _header->Length);

    var tailCount = _header->Length - index - 1;
    if (tailCount > 0) {
      Buffer.MemoryCopy(
        _header->Items + index + 1,
        _header->Items + index,
        (nuint)tailCount * (nuint)Unsafe.SizeOf<T>(),
        (nuint)tailCount * (nuint)Unsafe.SizeOf<T>());
    }

    _header->Length--;
  }

  /// <summary>Removes the element at <paramref name="index" /> by swapping in the last element in O(1).</summary>
  public readonly void RemoveAtSwapBack(int index) {
    ThrowIfDisposed();
    ArgumentOutOfRangeException.ThrowIfNegative(index);
    ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _header->Length);

    var last = _header->Length - 1;
    if (index != last) {
      _header->Items[index] = _header->Items[last];
    }

    _header->Length = last;
  }

  /// <summary>Sets the list length to <paramref name="newLength" />.</summary>
  public readonly void Resize(int newLength, bool clear = true) {
    ThrowIfDisposed();
    ArgumentOutOfRangeException.ThrowIfNegative(newLength);

    if (newLength > _header->Capacity) {
      EnsureCapacity(newLength);
    }

    if (clear && newLength > _header->Length) {
      new Span<T>(_header->Items + _header->Length, newLength - _header->Length).Clear();
    }

    _header->Length = newLength;
  }

  /// <summary>Ensures the list can store at least <paramref name="capacity" /> elements without reallocating.</summary>
  public readonly void EnsureCapacity(int capacity) {
    ThrowIfDisposed();
    ArgumentOutOfRangeException.ThrowIfNegative(capacity);
    if (capacity <= _header->Capacity) {
      return;
    }

    var newCapacity = _header->Capacity == 0 ? 4 : _header->Capacity;
    while (newCapacity < capacity) newCapacity *= 2;

    var bytes = checked((nuint)newCapacity * (nuint)Unsafe.SizeOf<T>());
    var next = (T*)NativeMemoryHelper.AllocateOrThrow(
      _allocator!,
      bytes,
      NativeMemoryHelper.AlignmentOf<T>(),
      clear: false);

    if (_header->Items is not null) {
      if (_header->Length > 0) {
        var copyBytes = checked((nuint)_header->Length * (nuint)Unsafe.SizeOf<T>());
        Buffer.MemoryCopy(_header->Items, next, bytes, copyBytes);
      }

      _allocator!.Free((nint)_header->Items);
    }

    _header->Items = next;
    _header->Capacity = newCapacity;
  }

  /// <summary>Clears the list without releasing its backing capacity.</summary>
  public readonly void Clear() {
    ThrowIfDisposed();
    _header->Length = 0;
  }

  /// <summary>Returns a writable <see cref="Span{T}" /> over the list's elements.</summary>
  public readonly Span<T> AsSpan() {
    ThrowIfDisposed();
    return _header->Length == 0 ? Span<T>.Empty : new Span<T>(_header->Items, _header->Length);
  }

  /// <summary>Returns a read-only <see cref="ReadOnlySpan{T}" /> over the list's elements.</summary>
  public readonly ReadOnlySpan<T> AsReadOnlySpan() {
    ThrowIfDisposed();
    return _header->Length == 0 ? ReadOnlySpan<T>.Empty : new ReadOnlySpan<T>(_header->Items, _header->Length);
  }

  /// <summary>Releases the list buffer and header immediately.</summary>
  public void Dispose() {
    var allocator = _allocator;
    var header = _header;
    _allocator = null;
    _header = null;

    if (allocator is null || header is null) {
      return;
    }

    if (header->Items is not null) {
      allocator.Free((nint)header->Items);
    }

    allocator.Free((nint)header);
  }

  /// <summary>Schedules disposal of the list buffer and header after <paramref name="dependency" /> completes.</summary>
  public JobHandle Dispose(JobHandle dependency) {
    var allocator = _allocator;
    var header = _header;
    _allocator = null;
    _header = null;

    if (allocator is null || header is null) {
      return dependency;
    }

    return NativeMemoryHelper.ScheduleFreeTwo(allocator, (nint)header->Items, (nint)header, dependency);
  }

  private readonly void ThrowIfDisposed()
    => ObjectDisposedException.ThrowIf(_allocator is null || _header is null, nameof(NativeList<T>));

  [StructLayout(LayoutKind.Auto)]
  private struct Header {
    public int Capacity;
    public T* Items;
    public int Length;
  }
}

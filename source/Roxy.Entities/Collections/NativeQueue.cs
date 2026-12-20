// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Roxy.Entities.Memory;

namespace Roxy.Entities.Collections;

/// <summary>Unmanaged FIFO ring-buffer queue backed by an <see cref="INativeAllocator" />.</summary>
[StructLayout(LayoutKind.Auto)]
public unsafe struct NativeQueue<T> : IDisposable where T : unmanaged {
  private INativeAllocator? _allocator;
  private Header* _header;

  /// <summary>Initializes a native queue with optional initial capacity.</summary>
  public NativeQueue(int initialCapacity = 0, INativeAllocator? allocator = null) {
    ArgumentOutOfRangeException.ThrowIfNegative(initialCapacity);
    _allocator = allocator ?? NativeAllocators.Persistent;
    _header = (Header*)NativeMemoryHelper.AllocateOrThrow(
      _allocator,
      (nuint)Unsafe.SizeOf<Header>(),
      NativeMemoryHelper.AlignmentOf<Header>(),
      true);

    if (initialCapacity > 0) {
      Grow(initialCapacity);
    }
  }

  /// <summary>Gets the number of elements currently in the queue.</summary>
  public readonly int Count {
    get
    {
      ThrowIfDisposed();
      return _header->Count;
    }
  }

  /// <summary>Gets whether the queue is initialized and has not been disposed.</summary>
  public readonly bool IsCreated => _allocator is not null && _header is not null;

  /// <summary>Gets whether the queue contains zero elements.</summary>
  public readonly bool IsEmpty => Count == 0;

  /// <summary>Adds <paramref name="item" /> to the back of the queue.</summary>
  public readonly void Enqueue(in T item) {
    ThrowIfDisposed();
    if (_header->Count == _header->Capacity) {
      Grow(Math.Max(4, _header->Capacity * 2));
    }

    _header->Items[_header->Tail] = item;
    _header->Tail = (_header->Tail + 1) % _header->Capacity;
    _header->Count++;
  }

  /// <summary>Attempts to remove and return the front element.</summary>
  public readonly bool TryDequeue(out T item) {
    ThrowIfDisposed();
    if (_header->Count == 0) {
      item = default;
      return false;
    }

    item = _header->Items[_header->Head];
    _header->Head = (_header->Head + 1) % _header->Capacity;
    _header->Count--;
    return true;
  }

  /// <summary>Removes and returns the front element, throwing if the queue is empty.</summary>
  public readonly T Dequeue() {
    if (!TryDequeue(out var item)) {
      throw new InvalidOperationException("Queue is empty.");
    }

    return item;
  }

  /// <summary>Attempts to read the front element without removing it.</summary>
  public readonly bool TryPeek(out T item) {
    ThrowIfDisposed();
    if (_header->Count == 0) {
      item = default;
      return false;
    }

    item = _header->Items[_header->Head];
    return true;
  }

  /// <summary>Clears all queued elements without releasing capacity.</summary>
  public readonly void Clear() {
    ThrowIfDisposed();
    _header->Head = 0;
    _header->Tail = 0;
    _header->Count = 0;
  }

  /// <summary>Releases the queue buffer and header immediately.</summary>
  public void Dispose() {
    var allocator = _allocator;
    var header = _header;
    _allocator = null;
    _header = null;

    if (allocator is null ||
        header is null) {
      return;
    }

    if (header->Items is not null) {
      allocator.Free((nint)header->Items);
    }

    allocator.Free((nint)header);
  }

  /// <summary>Schedules disposal of the queue buffer and header after <paramref name="dependency" /> completes.</summary>
  public JobHandle Dispose(JobHandle dependency) {
    var allocator = _allocator;
    var header = _header;
    _allocator = null;
    _header = null;

    if (allocator is null ||
        header is null) {
      return dependency;
    }

    return NativeMemoryHelper.ScheduleFreeTwo(allocator, (nint)header->Items, (nint)header, dependency);
  }

  private readonly void Grow(int newCapacity) {
    var bytes = checked((nuint)newCapacity * (nuint)Unsafe.SizeOf<T>());
    var next = (T*)NativeMemoryHelper.AllocateOrThrow(
      _allocator!,
      bytes,
      NativeMemoryHelper.AlignmentOf<T>(),
      false);

    if (_header->Items is not null) {
      for (var index = 0; index < _header->Count; index++)
        next[index] = _header->Items[(_header->Head + index) % _header->Capacity];

      _allocator!.Free((nint)_header->Items);
    }

    _header->Items = next;
    _header->Capacity = newCapacity;
    _header->Head = 0;
    _header->Tail = _header->Count;
  }

  private readonly void ThrowIfDisposed()
    => ObjectDisposedException.ThrowIf(_allocator is null || _header is null, nameof(NativeQueue<T>));

  [StructLayout(LayoutKind.Auto)]
  private struct Header {
    public int Capacity;
    public int Count;
    public int Head;
    public T* Items;
    public int Tail;
  }
}

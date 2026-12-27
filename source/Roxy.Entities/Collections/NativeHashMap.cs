// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Roxy.Entities.Memory;

namespace Roxy.Entities.Collections;

/// <summary>Unmanaged open-addressing hash map backed by an <see cref="INativeAllocator" />.</summary>
[StructLayout(LayoutKind.Auto)]
public unsafe struct NativeHashMap<TKey, TValue> : IDisposable
  where TKey : unmanaged, IEquatable<TKey>
  where TValue : unmanaged {
  private const byte EMPTY = 0;
  private const byte OCCUPIED = 1;
  private const byte TOMBSTONE = 2;

  private INativeAllocator? _allocator;
  private Header* _header;

  /// <summary>Initializes a native hash map with optional initial capacity.</summary>
  public NativeHashMap(int initialCapacity = 0, INativeAllocator? allocator = null) {
    ArgumentOutOfRangeException.ThrowIfNegative(initialCapacity);
    _allocator = allocator ?? NativeAllocators.Persistent;
    _header = (Header*)NativeMemoryHelper.AllocateOrThrow(
      _allocator,
      (nuint)Unsafe.SizeOf<Header>(),
      NativeMemoryHelper.AlignmentOf<Header>(),
      true);

    if (initialCapacity > 0) {
      var target = (int)BitOperations.RoundUpToPowerOf2((uint)Math.Max(8, (initialCapacity * 10 + 6) / 7));
      AllocateBuckets(target);
    }
  }

  /// <summary>Gets the number of entries in the map.</summary>
  public readonly int Count {
    get
    {
      ThrowIfDisposed();
      return _header->Count;
    }
  }

  /// <summary>Gets the current bucket capacity.</summary>
  public readonly int Capacity {
    get
    {
      ThrowIfDisposed();
      return _header->Capacity;
    }
  }

  /// <summary>Gets whether the map is initialized and has not been disposed.</summary>
  public readonly bool IsCreated => _allocator is not null && _header is not null;

  /// <summary>Gets whether the map contains zero entries.</summary>
  public readonly bool IsEmpty => Count == 0;

  /// <summary>Gets or sets the value associated with <paramref name="key" />.</summary>
  public readonly TValue this[TKey key] {
    get
    {
      if (!TryGetValue(key, out var value)) {
        throw new KeyNotFoundException($"Key '{key}' was not found.");
      }

      return value;
    }
    set
    {
      ThrowIfDisposed();
      EnsureInsertCapacity();
      InsertCore(key, in value, true);
    }
  }

  /// <summary>Attempts to insert <paramref name="key" /> and <paramref name="value" />.</summary>
  public readonly bool TryAdd(TKey key, in TValue value) {
    ThrowIfDisposed();
    EnsureInsertCapacity();
    return InsertCore(key, in value, false);
  }

  /// <summary>Inserts <paramref name="key" /> and <paramref name="value" />, throwing if the key exists.</summary>
  public readonly void Add(TKey key, in TValue value) {
    if (!TryAdd(key, in value)) {
      throw new ArgumentException($"An item with key '{key}' already exists.", nameof(key));
    }
  }

  /// <summary>Attempts to read the value for <paramref name="key" />.</summary>
  public readonly bool TryGetValue(TKey key, out TValue value) {
    ThrowIfDisposed();
    var slot = FindSlot(key);
    if (slot < 0) {
      value = default;
      return false;
    }

    value = _header->Values[slot];
    return true;
  }

  /// <summary>Returns whether <paramref name="key" /> exists in the map.</summary>
  public readonly bool ContainsKey(TKey key) {
    ThrowIfDisposed();
    return FindSlot(key) >= 0;
  }

  /// <summary>Removes <paramref name="key" /> from the map if present.</summary>
  public readonly bool Remove(TKey key) {
    ThrowIfDisposed();
    var slot = FindSlot(key);
    if (slot < 0) {
      return false;
    }

    _header->States[slot] = TOMBSTONE;
    _header->Count--;
    _header->Tombstones++;
    return true;
  }

  /// <summary>Removes all entries without releasing the bucket buffer.</summary>
  public readonly void Clear() {
    ThrowIfDisposed();
    if (_header->Capacity > 0) {
      new Span<byte>(_header->States, _header->Capacity).Clear();
    }

    _header->Count = 0;
    _header->Tombstones = 0;
  }

  /// <summary>Releases the map's native buffers immediately.</summary>
  public void Dispose() {
    var allocator = _allocator;
    var header = _header;
    _allocator = null;
    _header = null;

    if (allocator is null ||
        header is null) {
      return;
    }

    if (header->Buffer is not null) {
      allocator.Free((nint)header->Buffer);
    }

    allocator.Free((nint)header);
  }

  /// <summary>Schedules disposal of the map's native buffers after <paramref name="dependency" /> completes.</summary>
  public JobHandle Dispose(JobHandle dependency) {
    var allocator = _allocator;
    var header = _header;
    _allocator = null;
    _header = null;

    if (allocator is null ||
        header is null) {
      return dependency;
    }

    return NativeMemoryHelper.ScheduleFreeTwo(allocator, (nint)header->Buffer, (nint)header, dependency);
  }

  private readonly void EnsureInsertCapacity() {
    if (_header->Capacity == 0) {
      AllocateBuckets(8);
      return;
    }

    if ((_header->Count + _header->Tombstones + 1) * 10 > _header->Capacity * 7) {
      var nextCapacity = _header->Count * 2 > _header->Capacity / 2 ? _header->Capacity * 2 : _header->Capacity;
      Rehash(Math.Max(8, nextCapacity));
    }
  }

  private readonly bool InsertCore(TKey key, in TValue value, bool overwrite) {
    var mask = _header->Capacity - 1;
    var index = key.GetHashCode() & mask;
    var firstTombstone = -1;

    while (true) {
      var state = _header->States[index];
      if (state == EMPTY) {
        var target = firstTombstone >= 0 ? firstTombstone : index;
        if (firstTombstone >= 0) {
          _header->Tombstones--;
        }

        _header->States[target] = OCCUPIED;
        _header->Keys[target] = key;
        _header->Values[target] = value;
        _header->Count++;
        return true;
      }

      if (state == OCCUPIED &&
          _header->Keys[index].Equals(key)) {
        if (!overwrite) {
          return false;
        }

        _header->Values[index] = value;
        return true;
      }

      if (state == TOMBSTONE &&
          firstTombstone < 0) {
        firstTombstone = index;
      }

      index = index + 1 & mask;
    }
  }

  private readonly int FindSlot(TKey key) {
    if (_header->Count == 0 ||
        _header->Capacity == 0) {
      return -1;
    }

    var mask = _header->Capacity - 1;
    var index = key.GetHashCode() & mask;
    while (true) {
      var state = _header->States[index];
      if (state == EMPTY) {
        return -1;
      }

      if (state == OCCUPIED &&
          _header->Keys[index].Equals(key)) {
        return index;
      }

      index = index + 1 & mask;
    }
  }

  private readonly void Rehash(int newCapacity) {
    var oldBuffer = _header->Buffer;
    var oldKeys = _header->Keys;
    var oldValues = _header->Values;
    var oldStates = _header->States;
    var oldCapacity = _header->Capacity;

    AllocateBuckets(newCapacity);
    _header->Count = 0;
    _header->Tombstones = 0;

    for (var index = 0; index < oldCapacity; index++)
      if (oldStates[index] == OCCUPIED) {
        InsertCore(oldKeys[index], in oldValues[index], true);
      }

    if (oldBuffer is not null) {
      _allocator!.Free((nint)oldBuffer);
    }
  }

  private readonly void AllocateBuckets(int capacity) {
    var keyBytes = checked((nuint)capacity * (nuint)Unsafe.SizeOf<TKey>());
    var valueAlign = NativeMemoryHelper.AlignmentOf<TValue>();
    var valuesOffset = keyBytes + valueAlign - 1 & ~(valueAlign - 1);
    var valueBytes = checked((nuint)capacity * (nuint)Unsafe.SizeOf<TValue>());
    var statesOffset = valuesOffset + valueBytes;
    var totalBytes = statesOffset + (nuint)capacity;
    var baseAlign = Math.Max(NativeMemoryHelper.AlignmentOf<TKey>(), valueAlign);

    var buffer = (byte*)NativeMemoryHelper.AllocateOrThrow(_allocator!, totalBytes, baseAlign, false);
    var states = buffer + statesOffset;
    new Span<byte>(states, capacity).Clear();

    _header->Buffer = buffer;
    _header->Keys = (TKey*)buffer;
    _header->Values = (TValue*)(buffer + valuesOffset);
    _header->States = states;
    _header->Capacity = capacity;
  }

  private readonly void ThrowIfDisposed() {
    if (_allocator is null ||
        _header is null) {
      NativeMemoryHelper.ThrowDisposed(nameof(NativeHashMap<,>));
    }
  }

  [StructLayout(LayoutKind.Auto)]
  private struct Header {
    public byte* Buffer;
    public int Capacity;
    public int Count;
    public TKey* Keys;
    public byte* States;
    public int Tombstones;
    public TValue* Values;
  }
}

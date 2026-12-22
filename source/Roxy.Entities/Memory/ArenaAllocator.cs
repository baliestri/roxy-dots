// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Runtime.InteropServices;

namespace Roxy.Entities.Memory;

/// <summary>
///   Linear bump allocator backed by retained native chunks. Allocations are freed in bulk on
///   <see cref="Reset" /> or <see cref="Dispose" />.
/// </summary>
public sealed class ArenaAllocator : INativeAllocator, IDisposable {
  private readonly INativeAllocator _backing;

  private readonly nuint _chunkBytes;

  // A plain monitor, not a Lock: the first time a Lock blocks a thread it allocates its wait event, on whichever
  // thread blocked, so contention could break the allocation contract at any moment. A monitor allocates nothing.
  [SuppressMessage("Performance", "MA0158:Use System.Threading.Lock",
    Justification = "A Lock allocates its wait event the first time it blocks a thread; a monitor never allocates.")]
  [SuppressMessage("ReSharper", "ChangeFieldTypeToSystemThreadingLock",
    Justification = "A Lock allocates its wait event the first time it blocks a thread; a monitor never allocates.")]
  private readonly object _gate = new();

  private int _chunkCount;
  private Chunk[] _chunks = new Chunk[4];
  private int _currentChunk = -1;
  private bool _disposed;

  /// <summary>Initializes an arena allocator with the specified chunk size and backing allocator.</summary>
  public ArenaAllocator(nuint chunkBytes = 65536, INativeAllocator? backing = null) {
    ArgumentOutOfRangeException.ThrowIfZero(chunkBytes);
    _chunkBytes = chunkBytes;
    _backing = backing ?? NativeAllocators.Persistent;
  }

  /// <summary>Gets the total bytes currently allocated from the arena.</summary>
  public nuint UsedBytes {
    get
    {
      lock (_gate) {
        nuint total = 0;
        for (var index = 0; index <= _currentChunk; index++) total += _chunks[index].Offset;

        return total;
      }
    }
  }

  /// <summary>Gets the total native bytes currently retained by the arena.</summary>
  public nuint ReservedBytes {
    get
    {
      lock (_gate) {
        nuint total = 0;
        for (var index = 0; index < _chunkCount; index++) total += _chunks[index].Capacity;

        return total;
      }
    }
  }

  /// <summary>Releases all retained native chunks to the backing allocator.</summary>
  public void Dispose() {
    lock (_gate) {
      if (_disposed) {
        return;
      }

      _disposed = true;
      for (var index = 0; index < _chunkCount; index++) _backing.Free(_chunks[index].BaseAddress);

      _chunkCount = 0;
      _currentChunk = -1;
    }
  }

  /// <inheritdoc />
  public nint Allocate(nuint bytes, nuint alignment) {
    if (!BitOperations.IsPow2(alignment)) {
      throw new ArgumentOutOfRangeException(nameof(alignment), alignment, "Alignment must be a nonzero power of two.");
    }

    if (bytes == 0) {
      return 0;
    }

    lock (_gate) {
      ObjectDisposedException.ThrowIf(_disposed, this);
      if (TryAllocateInCurrentChunkLocked(bytes, alignment, out var address)) {
        return address;
      }

      return AllocateInNextOrNewChunkLocked(bytes, alignment);
    }
  }

  /// <inheritdoc />
  public void Free(nint address) { }

  /// <summary>Resets all chunk cursors to zero so retained native memory is reused.</summary>
  public void Reset() {
    lock (_gate) {
      ObjectDisposedException.ThrowIf(_disposed, this);
      for (var index = 0; index < _chunkCount; index++) _chunks[index].Offset = 0;

      _currentChunk = _chunkCount > 0 ? 0 : -1;
    }
  }

  private bool TryAllocateInCurrentChunkLocked(nuint bytes, nuint alignment, out nint address) {
    if (_currentChunk < 0) {
      address = 0;
      return false;
    }

    ref var chunk = ref _chunks[_currentChunk];
    var current = (nuint)chunk.BaseAddress + chunk.Offset;
    var aligned = AlignUp(current, alignment);
    var end = aligned + bytes;
    var limit = (nuint)chunk.BaseAddress + chunk.Capacity;

    if (end > limit) {
      address = 0;
      return false;
    }

    chunk.Offset = end - (nuint)chunk.BaseAddress;
    address = (nint)aligned;
    return true;
  }

  private nint AllocateInNextOrNewChunkLocked(nuint bytes, nuint alignment) {
    while (_currentChunk + 1 < _chunkCount) {
      _currentChunk++;
      if (TryAllocateInCurrentChunkLocked(bytes, alignment, out var reused)) {
        return reused;
      }
    }

    var requestCapacity = Math.Max(_chunkBytes, bytes);
    var requestAlignment = Math.Max(16, alignment);
    var baseAddress = _backing.Allocate(requestCapacity, requestAlignment);
    if (baseAddress == 0) {
#pragma warning disable MA0012 // A null native allocation must preserve the allocation-failure contract.
      throw new OutOfMemoryException("Native allocation failed.");
#pragma warning restore MA0012
    }

    if (_chunkCount == _chunks.Length) {
      Array.Resize(ref _chunks, _chunks.Length * 2);
    }

    _chunks[_chunkCount] = new Chunk(baseAddress, requestCapacity, bytes);
    _currentChunk = _chunkCount;
    _chunkCount++;
    return baseAddress;
  }

  private static nuint AlignUp(nuint value, nuint alignment)
    => value + alignment - 1 & ~(alignment - 1);

  [StructLayout(LayoutKind.Auto)]
  private struct Chunk(nint baseAddress, nuint capacity, nuint offset) {
    internal readonly nint BaseAddress = baseAddress;
    internal readonly nuint Capacity = capacity;
    internal nuint Offset = offset;
  }
}

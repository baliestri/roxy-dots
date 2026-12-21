// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.CompilerServices;
using Roxy.Entities.Memory;

namespace Roxy.Entities.Resources;

/// <summary>
///   Owns one native block per resource type of a World. It does no access checking of its own: the World only
///   reaches it under the access each operation requires.
/// </summary>
internal sealed class ResourceStore : IDisposable {
  // Every block starts on its own cache line, like chunk payloads; no type needs a stricter alignment.
  private const nuint ALIGNMENT = 64;

  private readonly INativeAllocator _allocator;
  private readonly Dictionary<Type, NativeBlock> _blocks = [];

  internal ResourceStore(INativeAllocator allocator)
    => _allocator = allocator;

  internal int Count => _blocks.Count;

  /// <summary>The sum of the sizes of the stored values, not of what the allocator reserved for them.</summary>
  internal long Bytes { get; private set; }

  public void Dispose() {
    foreach (var block in _blocks.Values) block.Dispose();
    _blocks.Clear();
    Bytes = 0;
  }

  internal bool Contains<T>() where T : unmanaged
    => _blocks.ContainsKey(typeof(T));

  /// <summary>Creates the resource or overwrites it in place; an existing block is never reallocated.</summary>
  internal unsafe void Set<T>(in T value) where T : unmanaged {
    // The argument may be a reference into the block that is about to be written.
    var snapshot = value;
    if (!_blocks.TryGetValue(typeof(T), out var block)) {
      block = NativeBlock.Allocate(_allocator, (nuint)sizeof(T), ALIGNMENT);
      try {
        _blocks.Add(typeof(T), block);
      }
      catch {
        // The block is not published yet, so nothing else can free it.
        block.Dispose();
        throw;
      }

      Bytes += sizeof(T);
    }

    Unsafe.AsRef<T>((void*)block.Address) = snapshot;
  }

  internal unsafe bool Remove<T>() where T : unmanaged {
    if (!_blocks.Remove(typeof(T), out var block)) {
      return false;
    }

    block.Dispose();
    Bytes -= sizeof(T);
    return true;
  }

  internal unsafe ref T Get<T>() where T : unmanaged {
    if (!_blocks.TryGetValue(typeof(T), out var block)) {
      throw new InvalidOperationException($"The World has no resource of type '{typeof(T)}'.");
    }

    return ref Unsafe.AsRef<T>((void*)block.Address);
  }

  internal unsafe bool TryCopyRaw<T>(byte* destination, int byteCount) where T : unmanaged {
    if (!_blocks.TryGetValue(typeof(T), out var block)) {
      return false;
    }

    if (sizeof(T) > 0) {
      ArgumentOutOfRangeException.ThrowIfLessThan(byteCount, sizeof(T));
      Buffer.MemoryCopy((void*)block.Address, destination, byteCount, sizeof(T));
    }

    return true;
  }

  internal unsafe void SetRaw<T>(byte* source, int byteCount) where T : unmanaged {
    if (sizeof(T) == 0) {
      var empty = default(T);
      Set(in empty);
      return;
    }

    ArgumentOutOfRangeException.ThrowIfLessThan(byteCount, sizeof(T));
    var value = Unsafe.ReadUnaligned<T>(source);
    Set(in value);
  }
}

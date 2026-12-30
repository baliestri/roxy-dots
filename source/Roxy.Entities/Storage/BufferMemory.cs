// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using Roxy.Entities.Memory;

namespace Roxy.Entities.Storage;

/// <summary>
///   The memory of the buffers of one World that outgrew their chunk. The headers in the chunks own the blocks; this
///   only allocates, frees, and counts them.
/// </summary>
internal sealed unsafe class BufferMemory {
  private readonly INativeAllocator _allocator;

  // A plain monitor, not a Lock: parallel systems grow buffers from several threads, and the first time a Lock blocks a
  // thread it allocates its wait event, which would break the allocation contract.
  [SuppressMessage("Performance", "MA0158:Use System.Threading.Lock",
    Justification = "A Lock allocates its wait event the first time it blocks a thread; a monitor never allocates.")]
  [SuppressMessage("ReSharper", "ChangeFieldTypeToSystemThreadingLock",
    Justification = "A Lock allocates its wait event the first time it blocks a thread; a monitor never allocates.")]
  private readonly object _gate = new();

  private long _bytes;
  private int _count;

  internal BufferMemory(INativeAllocator allocator)
    => _allocator = allocator;

  /// <summary>The blocks in use and their bytes, read together.</summary>
  internal (int Count, long Bytes) Usage {
    get
    {
      lock (_gate) {
        return (_count, _bytes);
      }
    }
  }

  /// <summary>Where the elements of a buffer are now.</summary>
  internal static byte* ElementsOf(BufferHeader* header)
    => header->Address != 0 ? (byte*)header->Address : (byte*)(header + 1);

  /// <summary>
  ///   Makes room for <paramref name="required" /> elements, more than fit now, and copies <paramref name="appended" />
  ///   right after the current ones, without changing the length. The bytes may come from the same buffer, because its
  ///   old memory is freed last. A failure changes nothing.
  /// </summary>
  internal void Grow(BufferHeader* header, int elementSize, int inlineCapacity, long required,
    ReadOnlySpan<byte> appended) {
    if (required > int.MaxValue) {
      ThrowOutOfMemory("A buffer cannot hold that many elements.");
    }

    var current = CapacityOf(header, inlineCapacity);
    var capacity = Math.Max(Math.Max((int)required, 4), (int)Math.Min(2L * current, int.MaxValue));
    Move(header, elementSize, capacity, appended);
  }

  /// <summary>
  ///   Returns the elements to the chunk when they fit there, and otherwise leaves no spare room outside it. The
  ///   buffer must be outside the chunk.
  /// </summary>
  internal void Trim(BufferHeader* header, int elementSize, int inlineCapacity) {
    if (header->Length > inlineCapacity) {
      Move(header, elementSize, header->Length, []);
      return;
    }

    var address = header->Address;
    var bytes = BytesOf(header, elementSize);
    Buffer.MemoryCopy((void*)address, header + 1, (long)inlineCapacity * elementSize,
      (long)header->Length * elementSize);
    header->Address = 0;
    header->OutsideCapacity = 0;
    Free(address, bytes);
  }

  /// <summary>Fills a header that is not in use with a copy of elements that do not fit inline.</summary>
  internal void Create(BufferHeader* header, int elementSize, ReadOnlySpan<byte> elements) {
    *header = default;
    var length = elements.Length / elementSize;
    Move(header, elementSize, length, elements);
    header->Length = length;
  }

  /// <summary>
  ///   Replaces the elements of a buffer with a copy of others that are not part of it. The room it has is used when
  ///   they fit there. A failure changes nothing.
  /// </summary>
  internal void Replace(BufferHeader* header, int elementSize, int inlineCapacity, ReadOnlySpan<byte> elements) {
    var length = elements.Length / elementSize;
    if (length <= CapacityOf(header, inlineCapacity)) {
      elements.CopyTo(new Span<byte>(ElementsOf(header), elements.Length));
    }
    else {
      var next = Reserve(elements);
      Release(header, elementSize);
      header->Address = next;
      header->OutsideCapacity = length;
    }

    header->Length = length;
  }

  /// <summary>
  ///   Adds a copy of elements that are not part of the buffer to its end, moving it to memory with more room when they
  ///   do not fit. A failure changes nothing.
  /// </summary>
  internal void Append(BufferHeader* header, int elementSize, int inlineCapacity, ReadOnlySpan<byte> elements) {
    var length = header->Length + (long)(elements.Length / elementSize);
    if (length > CapacityOf(header, inlineCapacity)) {
      Grow(header, elementSize, inlineCapacity, length, elements);
    }
    else {
      elements.CopyTo(new Span<byte>(ElementsOf(header) + (long)header->Length * elementSize, elements.Length));
    }

    header->Length = (int)length;
  }

  /// <summary>
  ///   Gives an empty buffer room for a number of elements, with none to spare when they do not fit in the row, and
  ///   returns it. The length stays zero until the elements are there.
  /// </summary>
  internal Span<byte> Prepare(BufferHeader* header, int elementSize, int inlineCapacity, int length) {
    var bytes = (long)length * elementSize;
    if (bytes > int.MaxValue) {
      ThrowOutOfMemory("A buffer cannot hold that many elements.");
    }

    if (length > inlineCapacity) {
      header->Address = Allocate(bytes);
      header->OutsideCapacity = length;
    }

    return new Span<byte>(ElementsOf(header), (int)bytes);
  }

  /// <summary>The last <paramref name="bytes" /> of the elements of a buffer.</summary>
  internal static Span<byte> LastElements(BufferHeader* header, int elementSize, int bytes)
    => new(ElementsOf(header) + ((long)header->Length * elementSize - bytes), bytes);

  /// <summary>Allocates a block with a copy of <paramref name="elements" /> that no header owns yet.</summary>
  internal nint Reserve(ReadOnlySpan<byte> elements) {
    var address = Allocate(elements.Length);
    elements.CopyTo(new Span<byte>((void*)address, elements.Length));
    return address;
  }

  /// <summary>Frees a block that no header came to own.</summary>
  internal void Cancel(long address, int bytes)
    => Free(address, bytes);

  /// <summary>Frees what a buffer has outside its chunk and leaves it empty.</summary>
  internal void Release(BufferHeader* header, int elementSize) {
    var address = header->Address;
    var bytes = BytesOf(header, elementSize);
    // Emptied first, so that an allocator that fails cannot make the block be freed twice.
    *header = default;
    if (address != 0) {
      Free(address, bytes);
    }
  }

  private static int CapacityOf(BufferHeader* header, int inlineCapacity)
    => header->Address != 0 ? header->OutsideCapacity : inlineCapacity;

  internal static long BytesOf(BufferHeader* header, int elementSize)
    => (long)header->OutsideCapacity * elementSize;

  private void Move(BufferHeader* header, int elementSize, int capacity, ReadOnlySpan<byte> appended) {
    var bytes = (long)capacity * elementSize;
    var next = Allocate(bytes);
    var used = (long)header->Length * elementSize;
    Buffer.MemoryCopy(ElementsOf(header), (void*)next, bytes, used);
    appended.CopyTo(new Span<byte>((byte*)next + used, appended.Length));
    var address = header->Address;
    var oldBytes = BytesOf(header, elementSize);
    header->Address = next;
    header->OutsideCapacity = capacity;
    if (address != 0) {
      Free(address, oldBytes);
    }
  }

  private nint Allocate(long bytes) {
    if (bytes > nint.MaxValue) {
      ThrowOutOfMemory("A buffer cannot hold that many elements.");
    }

    lock (_gate) {
      var address = _allocator.Allocate((nuint)bytes, BufferHeader.BYTES);
      if (address == 0) {
        ThrowOutOfMemory("Native allocation failed.");
      }

      _count++;
      _bytes += bytes;
      return address;
    }
  }

  private void Free(long address, long bytes) {
    lock (_gate) {
      _count--;
      _bytes -= bytes;
      _allocator.Free((nint)address);
    }
  }

  [DoesNotReturn]
  private static void ThrowOutOfMemory(string message)
#pragma warning disable MA0012 // A null native allocation must preserve the allocation-failure contract.
    => throw new OutOfMemoryException(message);
#pragma warning restore MA0012
}

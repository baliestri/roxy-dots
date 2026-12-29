// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Roxy.Entities.Access;
using Roxy.Entities.Storage;

namespace Roxy.Entities;

/// <summary>
///   Reads and changes the buffer of one entity. It points to the buffer, not to a copy, so copies of this value see
///   each other's changes. It must not be used after the run or scope it came from ends.
/// </summary>
/// <remarks>
///   A buffer that outgrows the room it has moves to other memory, and so does one that <see cref="TrimExcess" />
///   shrinks. References and spans taken before that are then invalid.
/// </remarks>
public readonly unsafe ref struct WriteBuffer<T> where T : unmanaged, IBufferElement {
  private readonly int _inlineCapacity;
  private readonly World? _owner;
  private readonly AccessToken _token;

  internal WriteBuffer(World owner, AccessToken token, nint header, int inlineCapacity) {
    _owner = owner;
    _token = token;
    Header = (BufferHeader*)header;
    _inlineCapacity = inlineCapacity;
  }

  /// <summary>The number of elements.</summary>
  public int Length => Header->Length;

  /// <summary>How many elements fit without moving the buffer to other memory.</summary>
  public int Capacity => CapacityOf(Header);

  /// <summary>Whether the buffer has no elements.</summary>
  public bool IsEmpty => Header->Length == 0;

  /// <summary>Borrows the element at <paramref name="index" />, until the buffer moves to other memory.</summary>
  public ref T this[int index] {
    get
    {
      var header = Header;
      ArgumentOutOfRangeException.ThrowIfNegative(index);
      ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, header->Length);
      return ref ElementsOf(header)[index];
    }
  }

  /// <summary>
  ///   Adds an element at the end. When there is no room for it, the buffer moves to other memory. The element may be
  ///   one of this buffer.
  /// </summary>
  public void Add(in T item) {
    var header = Header;
    var length = header->Length;
    if (length == CapacityOf(header)) {
      Grow(header, length + 1L, MemoryMarshal.AsBytes(new ReadOnlySpan<T>(in item)));
    }
    else {
      ElementsOf(header)[length] = item;
    }

    header->Length = length + 1;
  }

  /// <summary>
  ///   Adds elements at the end, in order. When there is no room for them, the buffer moves to other memory. They may be
  ///   elements of this buffer.
  /// </summary>
  public void AddRange(ReadOnlySpan<T> items) {
    var header = Header;
    var length = header->Length;
    if (items.Length > CapacityOf(header) - length) {
      Grow(header, (long)length + items.Length, MemoryMarshal.AsBytes(items));
    }
    else {
      items.CopyTo(new Span<T>(ElementsOf(header) + length, items.Length));
    }

    header->Length = length + items.Length;
  }

  /// <summary>Removes the element at <paramref name="index" /> and keeps the order of the others.</summary>
  public void RemoveAt(int index) {
    var header = Header;
    ArgumentOutOfRangeException.ThrowIfNegative(index);
    ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, header->Length);
    var elements = new Span<T>(ElementsOf(header), header->Length);
    elements[(index + 1)..].CopyTo(elements[index..]);
    header->Length--;
  }

  /// <summary>
  ///   Removes the element at <paramref name="index" /> and moves the last one into its place, which costs the same for
  ///   any length.
  /// </summary>
  public void RemoveAtSwapBack(int index) {
    var header = Header;
    ArgumentOutOfRangeException.ThrowIfNegative(index);
    ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, header->Length);
    var elements = ElementsOf(header);
    elements[index] = elements[--header->Length];
  }

  /// <summary>
  ///   Sets the number of elements. Those that are new are zero bytes, or have no specified value when
  ///   <paramref name="clear" /> is false. When there is no room for them, the buffer moves to other memory.
  /// </summary>
  public void Resize(int newLength, bool clear = true) {
    var header = Header;
    ArgumentOutOfRangeException.ThrowIfNegative(newLength);
    var length = header->Length;
    if (newLength > CapacityOf(header)) {
      Grow(header, newLength, []);
    }

    if (clear && newLength > length) {
      new Span<T>(ElementsOf(header) + length, newLength - length).Clear();
    }

    header->Length = newLength;
  }

  /// <summary>
  ///   Makes room for at least <paramref name="capacity" /> elements in all. When there is not enough, the buffer moves
  ///   to other memory.
  /// </summary>
  public void EnsureCapacity(int capacity) {
    var header = Header;
    ArgumentOutOfRangeException.ThrowIfNegative(capacity);
    if (capacity > CapacityOf(header)) {
      Grow(header, capacity, []);
    }
  }

  /// <summary>
  ///   Gives back the room that is not used outside the chunk. The elements return to the chunk when they fit there, and
  ///   otherwise move to memory of their exact size. No other operation makes a buffer smaller.
  /// </summary>
  public void TrimExcess() {
    var header = Header;
    if (header->Address != 0 &&
        header->OutsideCapacity != header->Length) {
      _owner!.TrimBuffer(_token, header, Unsafe.SizeOf<T>(), _inlineCapacity);
    }
  }

  /// <summary>Removes every element and keeps the room they had.</summary>
  public void Clear()
    => Header->Length = 0;

  /// <summary>Borrows every element, in order, until the buffer moves to other memory.</summary>
  public Span<T> AsSpan() {
    var header = Header;
    return new Span<T>(ElementsOf(header), header->Length);
  }

  /// <summary>Like <see cref="AsSpan" />, for reading.</summary>
  public ReadOnlySpan<T> AsReadOnlySpan()
    => AsSpan();

  private BufferHeader* Header {
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    get
    {
      if (field is null) {
        ThrowNoOwner();
      }

      return field;
    }
  }

  private int CapacityOf(BufferHeader* header)
    => header->Address != 0 ? header->OutsideCapacity : _inlineCapacity;

  // Not inlined, so that adding an element that fits stays small.
  [MethodImpl(MethodImplOptions.NoInlining)]
  private void Grow(BufferHeader* header, long required, ReadOnlySpan<byte> appended)
    => _owner!.GrowBuffer(_token, header, Unsafe.SizeOf<T>(), _inlineCapacity, required, appended);

  private static T* ElementsOf(BufferHeader* header)
    => (T*)BufferMemory.ElementsOf(header);

  [DoesNotReturn]
  private static void ThrowNoOwner()
    => throw new InvalidOperationException("Buffer has no owning World.");
}

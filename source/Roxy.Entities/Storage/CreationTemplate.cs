// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.InteropServices;
using Roxy.Entities.Registration;

namespace Roxy.Entities.Storage;

/// <summary>What the row of a new entity holds: its archetype, and the first value and state of each component.</summary>
internal sealed class CreationTemplate {
  // One entry per bit column, in layout order.
  private readonly bool[] _enabled;

  // The buffers whose elements do not fit in a row. Their value has everything but the address of the elements.
  private readonly OutsideBuffer[] _outside;

  // One entry per data column, in layout order: a whole row, or null for zero bytes.
  private readonly byte[]?[] _values;

  internal CreationTemplate(Archetype destination, ReadOnlySpan<TemplateComponent> components) {
    Destination = destination;
    var layout = destination.Layout;
    _values = new byte[]?[layout.Columns.Length];
    _enabled = new bool[layout.EnableColumns.Length];
    var outside = new List<OutsideBuffer>();
    foreach (var (component, value, enabled) in components) {
      if (!component.IsTag) {
        var column = layout.GetColumn(component.Id);
        _values[column.Index] = value is not null && component.IsBuffer
          ? CreateBufferRow(component, column, value, outside)
          : value;
      }

      for (var index = 0; index < _enabled.Length; index++)
        if (layout.EnableColumns[index].Id == component.Id) {
          _enabled[index] = enabled;
        }
    }

    _outside = [.. outside];
  }

  internal Archetype Destination { get; }

  /// <summary>
  ///   Whether creating an entity takes memory outside the chunk, given by <see cref="Reserve" /> and
  ///   <see cref="PlaceOutside" />.
  /// </summary>
  internal bool HasOutsideBuffers => _outside.Length != 0;

  /// <summary>
  ///   Finds where the data of a component is. Fails for a tag, for a buffer, and for a component outside the set.
  /// </summary>
  internal ColumnLayout RequireColumn(RegisteredComponent component) {
    if (component.IsTag) {
      throw new InvalidOperationException("Tags have no data storage.");
    }

    if (component.IsBuffer) {
      throw RegisteredComponent.BufferUsedAsValue();
    }

    return Destination.Layout.TryGetColumn(component.Id, out var column)
      ? column
      : throw new InvalidOperationException("Component is not part of the blueprint.");
  }

  /// <summary>Finds where a buffer is. Fails for one outside the set.</summary>
  internal ColumnLayout RequireBufferColumn(RegisteredComponent component)
    => Destination.Layout.TryGetColumn(component.Id, out var column)
      ? column
      : throw new InvalidOperationException("Component is not part of the blueprint.");

  /// <summary>Reserves the memory outside the chunks of a number of new entities.</summary>
  internal void Reserve(BufferReservations reservations, int count) {
    foreach (var buffer in _outside)
      for (var index = 0; index < count; index++)
        reservations.Add(buffer.Elements);
  }

  /// <summary>
  ///   Gives the buffers of rows that <see cref="Write" /> has written their memory. The rows are those of the
  ///   entities from <paramref name="created" /> on, of the <paramref name="total" /> it was reserved for.
  /// </summary>
  internal unsafe void PlaceOutside(BufferReservations reservations, ChunkRows rows, int created, int total) {
    for (var buffer = 0; buffer < _outside.Length; buffer++) {
      var address = (byte*)rows.Chunk.AddressOf(_outside[buffer].Column, rows.First);
      for (var row = 0; row < rows.Count; row++)
        ((BufferHeader*)(address + (long)row * _outside[buffer].Column.ElementSize))->Address =
          reservations.AddressOf(checked(buffer * total + created + row));
    }
  }

  /// <summary>
  ///   Writes every component of new rows of a chunk of <see cref="Destination" />. The payload is not cleared between
  ///   uses, so nothing is left as it was.
  /// </summary>
  internal unsafe void Write(ChunkDescriptor chunk, int first, int count) {
    var layout = Destination.Layout;
    for (var index = 0; index < _values.Length; index++) {
      var column = layout.Columns[index];
      var address = (void*)chunk.AddressOf(column, first);
      if (_values[index] is { } value) {
        Repeat(value, new Span<byte>(address, checked(count * column.ElementSize)));
      }
      else {
        NativeMemory.Clear(address, checked((nuint)count * (nuint)column.ElementSize));
      }
    }

    for (var index = 0; index < _enabled.Length; index++) {
      var column = layout.EnableColumns[index];
      for (var row = first; row < first + count; row++) chunk.SetEnabled(column, row, _enabled[index]);
    }
  }

  // The bytes of a row with these elements, or with only their number when they do not fit in it.
  private static byte[] CreateBufferRow(RegisteredComponent component, ColumnLayout column, byte[] elements,
    List<OutsideBuffer> outside) {
    var row = new byte[column.ElementSize];
    var length = elements.Length / component.ElementSize;
    var header = new BufferHeader { Length = length };
    if (length <= component.InlineCapacity) {
      elements.CopyTo(row, BufferHeader.BYTES);
    }
    else {
      header.OutsideCapacity = length;
      outside.Add(new OutsideBuffer(column, elements));
    }

    MemoryMarshal.Write(row, in header);
    return row;
  }

  /// <summary>
  ///   Fills the rows of a column with copies of one. Each step copies everything written so far, so the number of
  ///   copies grows with the logarithm of the rows.
  /// </summary>
  internal static void Repeat(ReadOnlySpan<byte> value, Span<byte> destination) {
    value.CopyTo(destination);
    for (var written = value.Length; written < destination.Length; written *= 2) {
      var length = Math.Min(written, destination.Length - written);
      destination[..length].CopyTo(destination[written..]);
    }
  }

  [StructLayout(LayoutKind.Auto)]
  private readonly record struct OutsideBuffer(ColumnLayout Column, byte[] Elements);
}

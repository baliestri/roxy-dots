// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.InteropServices;
using Roxy.Entities.Registration;

namespace Roxy.Entities.Storage;

/// <summary>What the row of a new entity holds: its archetype, and the first value and state of each component.</summary>
internal sealed class CreationTemplate {
  // One entry per bit column, in layout order.
  private readonly bool[] _enabled;

  // One entry per data column, in layout order. Null stands for zero bytes.
  private readonly byte[]?[] _values;

  internal CreationTemplate(Archetype destination, ReadOnlySpan<TemplateComponent> components) {
    Destination = destination;
    var layout = destination.Layout;
    _values = new byte[]?[layout.Columns.Length];
    _enabled = new bool[layout.EnableColumns.Length];
    foreach (var (component, value, enabled) in components) {
      if (!component.IsTag) {
        _values[layout.GetColumn(component.Id).Index] = value;
      }

      for (var index = 0; index < _enabled.Length; index++)
        if (layout.EnableColumns[index].Id == component.Id) {
          _enabled[index] = enabled;
        }
    }
  }

  internal Archetype Destination { get; }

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

  // Each step copies everything written so far, so the number of copies grows with the logarithm of the rows.
  private static void Repeat(ReadOnlySpan<byte> value, Span<byte> destination) {
    value.CopyTo(destination);
    for (var written = value.Length; written < destination.Length; written *= 2) {
      var length = Math.Min(written, destination.Length - written);
      destination[..length].CopyTo(destination[written..]);
    }
  }
}

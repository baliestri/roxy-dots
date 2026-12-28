// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.InteropServices;
using Roxy.Entities.Registration;

namespace Roxy.Entities.Storage;

/// <summary>
///   Where an entity created with a whole set of components goes: its archetype, and the place of each component in
///   the order the set was given.
/// </summary>
internal sealed class CreationPlan {
  // Apart from the columns, which every creation goes through.
  private readonly Elements[] _buffers;
  private readonly Column[] _columns;

  internal CreationPlan(Archetype destination, ReadOnlySpan<RegisteredComponent> components) {
    Destination = destination;
    _columns = new Column[components.Length];
    _buffers = new Elements[components.Length];
    for (var index = 0; index < components.Length; index++)
      if (!components[index].IsTag) {
        var layout = destination.Layout.GetColumn(components[index].Id);
        _columns[index] = new Column(layout.Offset, layout.ElementSize);
        _buffers[index] = new Elements(components[index].ElementSize, components[index].InlineCapacity);
      }
  }

  internal Archetype Destination { get; }

  /// <summary>One place per component of the set, in the order it was given.</summary>
  internal ReadOnlySpan<Column> Columns => _columns;

  /// <summary>
  ///   What the buffers of the set take, in the same order. The size of an element is zero for anything else.
  /// </summary>
  internal ReadOnlySpan<Elements> Buffers => _buffers;

  /// <summary>The place of one component in a chunk of the destination. The size of a tag is zero.</summary>
  [StructLayout(LayoutKind.Auto)]
  internal readonly record struct Column(int Offset, int Size);

  /// <summary>The size of one element of a buffer, and how many of them a row holds.</summary>
  [StructLayout(LayoutKind.Auto)]
  internal readonly record struct Elements(int Size, int InlineCapacity) {
    /// <summary>Whether so many bytes of elements fit in the row.</summary>
    internal bool FitInline(int bytes)
      => bytes <= Size * InlineCapacity;
  }
}

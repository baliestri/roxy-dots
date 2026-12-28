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
  private readonly Column[] _columns;

  internal CreationPlan(Archetype destination, ReadOnlySpan<RegisteredComponent> components) {
    Destination = destination;
    _columns = new Column[components.Length];
    for (var index = 0; index < components.Length; index++)
      if (!components[index].IsTag) {
        var layout = destination.Layout.GetColumn(components[index].Id);
        _columns[index] = new Column(layout.Offset, layout.ElementSize);
      }
  }

  internal Archetype Destination { get; }

  /// <summary>One place per component of the set, in the order it was given.</summary>
  internal ReadOnlySpan<Column> Columns => _columns;

  /// <summary>The place of one component in a chunk of the destination. The size of a tag is zero.</summary>
  [StructLayout(LayoutKind.Auto)]
  internal readonly record struct Column(int Offset, int Size);
}

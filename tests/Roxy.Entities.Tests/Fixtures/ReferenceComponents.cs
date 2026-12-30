// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using Roxy.Entities.Serialization;
using static Roxy.Entities.Tests.Fixtures.TestBuffers;

namespace Roxy.Entities.Tests.Fixtures;

/// <summary>Components and buffers that hold handles, with the mappers a module would generate for them.</summary>
internal static class ReferenceComponents {
  /// <summary>How many <see cref="Seat" /> a row holds.</summary>
  internal const int INLINE_SEATS = 2;

  internal static RuntimeBuilder CreateReferenceBuilder()
    => CreateBuilder()
      .RegisterComponent<Pair>(nameof(Pair))
      .MapEntityReferences<Pair>(MapPair)
      .RegisterBuffer<Seat>(nameof(Seat), inlineCapacity: INLINE_SEATS)
      .MapEntityReferences(static (ref Seat seat, EntityReferenceMap map)
        => seat = seat with { Occupant = map.Map(seat.Occupant) })
      .RegisterComponent<Packed>(nameof(Packed))
      .MapEntityReferences(static (ref Packed packed, EntityReferenceMap map)
        => packed.Target = map.Map(packed.Target))
      .RegisterComponent<Unmapped>(nameof(Unmapped))
      .RegisterComponent<Reading>(nameof(Reading))
      .RegisterBuffer<UnmappedSeat>(nameof(UnmappedSeat));

  internal static void MapPair(ref Pair pair, EntityReferenceMap map) {
    pair.First = map.Map(pair.First);
    pair.Second = map.Map(pair.Second);
  }

  /// <summary>Two handles with other data between them.</summary>
  [Component]
  [StructLayout(LayoutKind.Sequential)]
  internal record struct Pair(Entity First, int Number, Entity Second) : IComponent;

  [BufferElement(InlineCapacity = INLINE_SEATS)]
  [StructLayout(LayoutKind.Sequential)]
  [SuppressMessage("ReSharper", "NotAccessedPositionalProperty.Global",
    Justification = "Tests only look at the bytes, or compare through record equality.")]
  internal readonly record struct Seat(int Number, Entity Occupant) : IBufferElement;

  /// <summary>A handle that is not aligned.</summary>
  [Component]
  [StructLayout(LayoutKind.Sequential, Pack = 1)]
  internal struct Packed(byte kind, Entity target) : IComponent {
    public readonly byte Kind = kind;
    public Entity Target = target;
  }

  /// <summary>A component whose handle no mapper reaches.</summary>
  [Component]
  [StructLayout(LayoutKind.Sequential)]
  [SuppressMessage("ReSharper", "NotAccessedPositionalProperty.Global",
    Justification = "Tests only look at the bytes, or compare through record equality.")]
  internal record struct Unmapped(int Number, Entity Target) : IComponent;

  /// <summary>A component without handles, whose bytes can look like the start of one.</summary>
  [Component]
  [StructLayout(LayoutKind.Sequential)]
  [SuppressMessage("ReSharper", "NotAccessedPositionalProperty.Global",
    Justification = "Tests only look at the bytes, or compare through record equality.")]
  internal record struct Reading(int Id, float Level) : IComponent;

  [BufferElement]
  [SuppressMessage("ReSharper", "NotAccessedPositionalProperty.Global",
    Justification = "Tests only look at the bytes, or compare through record equality.")]
  internal readonly record struct UnmappedSeat(Entity Occupant) : IBufferElement;
}

// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.InteropServices;

namespace Roxy.Entities;

/// <summary>A transient storage identity. The default value is invalid.</summary>
[StructLayout(LayoutKind.Sequential)]
public readonly struct Entity : IEquatable<Entity> {
  public readonly ulong WorldId;
  public readonly uint Index;
  public readonly uint Generation;

  internal Entity(ulong worldId, uint index, uint generation) {
    WorldId = worldId;
    Index = index;
    Generation = generation;
  }

  public bool Equals(Entity other)
    => WorldId == other.WorldId && Index == other.Index && Generation == other.Generation;

  public override bool Equals(object? obj)
    => obj is Entity other && Equals(other);

  public override int GetHashCode()
    => HashCode.Combine(WorldId, Index, Generation);

  public static bool operator ==(Entity left, Entity right)
    => left.Equals(right);

  public static bool operator !=(Entity left, Entity right)
    => !left.Equals(right);
}

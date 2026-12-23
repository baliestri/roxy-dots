// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.InteropServices;

namespace Roxy.Entities;

/// <summary>A transient storage identity. The default value is invalid.</summary>
[StructLayout(LayoutKind.Sequential)]
public readonly struct Entity : IEquatable<Entity> {
  /// <summary>
  ///   The <see cref="World.Id" /> of the World that created the entity. Zero only in an invalid handle.
  /// </summary>
  public readonly ulong WorldId;

  /// <summary>The position of the entity in its World. It is reused after the entity is destroyed.</summary>
  public readonly uint Index;

  /// <summary>
  ///   Tells apart the entities that used the same <see cref="Index" />. Zero only in an invalid handle.
  /// </summary>
  public readonly uint Generation;

  internal Entity(ulong worldId, uint index, uint generation) {
    WorldId = worldId;
    Index = index;
    Generation = generation;
  }

  /// <summary>
  ///   Whether both handles name the same entity of the same World. It does not tell whether the entity is alive.
  /// </summary>
  public bool Equals(Entity other)
    => WorldId == other.WorldId && Index == other.Index && Generation == other.Generation;

  /// <inheritdoc />
  public override bool Equals(object? obj)
    => obj is Entity other && Equals(other);

  /// <inheritdoc />
  public override int GetHashCode()
    => HashCode.Combine(WorldId, Index, Generation);

  /// <inheritdoc cref="Equals(Entity)" />
  public static bool operator ==(Entity left, Entity right)
    => left.Equals(right);

  /// <summary>Whether the handles name different entities.</summary>
  public static bool operator !=(Entity left, Entity right)
    => !left.Equals(right);
}

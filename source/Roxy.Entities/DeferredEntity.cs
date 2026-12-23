// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Roxy.Entities;

/// <summary>
///   An entity whose creation was recorded in a command buffer and has not happened yet. Only the buffer that
///   issued it accepts it, as the target of later commands and, after playback, to resolve the created entity.
///   The default value is invalid.
/// </summary>
/// <remarks>
///   It refers to its buffer, so it is not an unmanaged type and cannot be stored in a component. There is no
///   conversion to <see cref="Entity" />: the entity does not exist until playback.
/// </remarks>
[StructLayout(LayoutKind.Auto)]
public readonly struct DeferredEntity : IEquatable<DeferredEntity> {
  internal DeferredEntity(CommandBuffer owner, int index, int epoch) {
    Owner = owner;
    Index = index;
    Epoch = epoch;
  }

  internal CommandBuffer? Owner { get; }

  /// <summary>The position among the creations of one recording.</summary>
  internal int Index { get; }

  /// <summary>Identifies the recording; a buffer starts a new one on every Reset.</summary>
  internal int Epoch { get; }

  /// <summary>Whether both values refer to the same creation of the same recording of one buffer.</summary>
  public bool Equals(DeferredEntity other)
    => ReferenceEquals(Owner, other.Owner) && Index == other.Index && Epoch == other.Epoch;

  /// <inheritdoc />
  public override bool Equals(object? obj)
    => obj is DeferredEntity other && Equals(other);

  /// <inheritdoc />
  public override int GetHashCode()
    => HashCode.Combine(RuntimeHelpers.GetHashCode(Owner), Index, Epoch);

  /// <inheritdoc cref="Equals(DeferredEntity)" />
  public static bool operator ==(DeferredEntity left, DeferredEntity right)
    => left.Equals(right);

  /// <summary>Whether the values refer to different creations.</summary>
  public static bool operator !=(DeferredEntity left, DeferredEntity right)
    => !left.Equals(right);
}

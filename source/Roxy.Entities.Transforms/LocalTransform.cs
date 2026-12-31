// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Numerics;
using System.Runtime.InteropServices;

namespace Roxy.Entities.Transforms;

/// <summary>
///   The position, rotation, and scale of the entity relative to its parent, or to the world when it has none. The default
///   value has zero scale; start from <see cref="Identity" />.
/// </summary>
[Component]
[StructLayout(LayoutKind.Sequential)]
public struct LocalTransform : IComponent {
  /// <summary>The position.</summary>
  public Vector3 Position;

  /// <summary>The rotation, which must be a unit quaternion.</summary>
  public Quaternion Rotation;

  /// <summary>The scale on each axis, applied before the rotation.</summary>
  public Vector3 Scale;

  /// <summary>No translation, no rotation, and a scale of one.</summary>
  public static LocalTransform Identity { get; } = new() { Rotation = Quaternion.Identity, Scale = Vector3.One };

  /// <summary>
  ///   Splits a matrix of <see cref="ToMatrix" />, or a product of them. It is exact up to rounding for a matrix without
  ///   shear. With shear, it keeps the position and the direction of the X axis, and loses the shear.
  /// </summary>
  public static LocalTransform FromMatrix(in Matrix4x4 matrix)
    => TransformMath.FromMatrix(in matrix);

  /// <summary>The matrix that scales, then rotates, then translates.</summary>
  public readonly Matrix4x4 ToMatrix()
    => TransformMath.ToMatrix(in this);
}

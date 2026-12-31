// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Numerics;
using System.Runtime.InteropServices;

namespace Roxy.Entities.Transforms;

/// <summary>
///   The arithmetic of the package. The operators of <see cref="Matrix4x4" /> may use fused instructions where the
///   processor has them, which round differently. Here every multiplication and addition is written out, so the same
///   transforms give the same bits everywhere.
/// </summary>
internal static class TransformMath {
  // Below this part of the length of an axis, what is left of it is rounding, and has no direction.
  private const float NEGLIGIBLE = 1e-6f;

  internal static Matrix4x4 ToMatrix(in LocalTransform local) {
    var rotation = local.Rotation;
    var scale = local.Scale;
    var x2 = rotation.X + rotation.X;
    var y2 = rotation.Y + rotation.Y;
    var z2 = rotation.Z + rotation.Z;
    var xx = rotation.X * x2;
    var yy = rotation.Y * y2;
    var zz = rotation.Z * z2;
    var xy = rotation.X * y2;
    var xz = rotation.X * z2;
    var yz = rotation.Y * z2;
    var wx = rotation.W * x2;
    var wy = rotation.W * y2;
    var wz = rotation.W * z2;
    return new Matrix4x4 {
      M11 = (1 - (yy + zz)) * scale.X,
      M12 = (xy + wz) * scale.X,
      M13 = (xz - wy) * scale.X,
      M21 = (xy - wz) * scale.Y,
      M22 = (1 - (xx + zz)) * scale.Y,
      M23 = (yz + wx) * scale.Y,
      M31 = (xz + wy) * scale.Z,
      M32 = (yz - wx) * scale.Z,
      M33 = (1 - (xx + yy)) * scale.Z,
      M41 = local.Position.X,
      M42 = local.Position.Y,
      M43 = local.Position.Z,
      M44 = 1
    };
  }

  /// <summary>
  ///   <paramref name="local" /> followed by <paramref name="parent" />, both with 0, 0, 0, 1 in the fourth column, which
  ///   the result has too.
  /// </summary>
  internal static Matrix4x4 Multiply(in Matrix4x4 local, in Matrix4x4 parent) {
    var x = new Vector4(parent.M11, parent.M12, parent.M13, parent.M14);
    var y = new Vector4(parent.M21, parent.M22, parent.M23, parent.M24);
    var z = new Vector4(parent.M31, parent.M32, parent.M33, parent.M34);
    var first = x * local.M11 + y * local.M12 + z * local.M13;
    var second = x * local.M21 + y * local.M22 + z * local.M23;
    var third = x * local.M31 + y * local.M32 + z * local.M33;
    var fourth = x * local.M41 + y * local.M42 + z * local.M43;
    // The fourth column is not computed: the sum of negative zeros is a negative zero.
    return new Matrix4x4(first.X, first.Y, first.Z, 0, second.X, second.Y, second.Z, 0, third.X, third.Y, third.Z, 0,
      fourth.X + parent.M41, fourth.Y + parent.M42, fourth.Z + parent.M43, 1);
  }

  /// <summary>The world transform of an entity below <paramref name="above" />, or of one that is not below any.</summary>
  internal static Matrix4x4 ToWorld(in LocalTransform local, in Matrix4x4? above) {
    var matrix = ToMatrix(in local);
    return above is { } parent ? Multiply(in matrix, in parent) : matrix;
  }

  internal static bool SameBits(in Matrix4x4 left, in Matrix4x4 right)
    => MemoryMarshal.AsBytes(new ReadOnlySpan<Matrix4x4>(in left))
      .SequenceEqual(MemoryMarshal.AsBytes(new ReadOnlySpan<Matrix4x4>(in right)));

  /// <summary>
  ///   Makes the axes perpendicular one after the other, starting with X. The scale of each one is what it has along the
  ///   direction it is given, which is negative when the matrix mirrors.
  /// </summary>
  internal static LocalTransform FromMatrix(in Matrix4x4 matrix) {
    var rowX = new Vector3(matrix.M11, matrix.M12, matrix.M13);
    var rowY = new Vector3(matrix.M21, matrix.M22, matrix.M23);
    var rowZ = new Vector3(matrix.M31, matrix.M32, matrix.M33);
    // An axis without scale has no direction. Any that is perpendicular to the others will do.
    var hasX = TryNormalize(rowX, out var x);
    var hasY = TryNormalize(rowY, out var y);
    var hasZ = TryNormalize(rowZ, out var z);
    if (!hasX) {
      x = hasY && hasZ && TryNormalize(Vector3.Cross(y, z), out var normal) ? normal :
        hasY ? Perpendicular(y) :
        hasZ ? Perpendicular(z) : Vector3.UnitX;
    }

    if (!hasY ||
        !TryReject(y, x, out y)) {
      y = hasZ && TryReject(z, x, out z) ? Vector3.Cross(z, x) : Perpendicular(x);
    }

    z = Vector3.Cross(x, y);
    var rotation = Quaternion.CreateFromRotationMatrix(new Matrix4x4(x.X, x.Y, x.Z, 0, y.X, y.Y, y.Z, 0, z.X, z.Y, z.Z,
      0, 0, 0, 0, 1));
    return new LocalTransform {
      Position = matrix.Translation,
      Rotation = Quaternion.Normalize(rotation),
      Scale = new Vector3(Vector3.Dot(rowX, x), Vector3.Dot(rowY, y), Vector3.Dot(rowZ, z))
    };
  }

  // Divides by the largest coordinate first, so that the square of a very small or large one can be represented.
  private static bool TryNormalize(Vector3 vector, out Vector3 direction) {
    var absolute = Vector3.Abs(vector);
    var largest = Math.Max(absolute.X, Math.Max(absolute.Y, absolute.Z));
    if (!(largest > 0)) {
      direction = default;
      return false;
    }

    direction = Vector3.Normalize(new Vector3(vector.X / largest, vector.Y / largest, vector.Z / largest));
    return true;
  }

  /// <summary>The direction of what <paramref name="vector" /> has perpendicular to <paramref name="axis" />.</summary>
  private static bool TryReject(Vector3 vector, Vector3 axis, out Vector3 direction) {
    var rejected = vector - axis * Vector3.Dot(vector, axis);
    if (rejected.LengthSquared() <= NEGLIGIBLE * NEGLIGIBLE) {
      direction = default;
      return false;
    }

    // Once more, because the first difference of two almost equal vectors is mostly rounding.
    direction = Vector3.Normalize(rejected);
    direction = Vector3.Normalize(direction - axis * Vector3.Dot(direction, axis));
    return true;
  }

  private static Vector3 Perpendicular(Vector3 axis) {
    var other = Math.Abs(axis.X) < 0.5f ? Vector3.UnitX : Vector3.UnitY;
    return Vector3.Normalize(Vector3.Cross(axis, other));
  }
}

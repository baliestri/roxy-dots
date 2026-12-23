// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.InteropServices;
using Stride.Core.Mathematics;

namespace Roxy.Entities.Stride;

/// <summary>
///   The world transform of one instance, in the order of the first twelve floats of a Stride <see cref="Matrix" />.
///   <c>BasisXY</c> is the Y coordinate of the X axis. The default value has zero scale and draws nothing visible.
/// </summary>
[Component]
[StructLayout(LayoutKind.Sequential)]
public struct InstanceTransform : IComponent {
  /// <summary>The X coordinate of the X axis.</summary>
  public float BasisXX;

  /// <summary>The X coordinate of the Y axis.</summary>
  public float BasisYX;

  /// <summary>The X coordinate of the Z axis.</summary>
  public float BasisZX;

  /// <summary>The X coordinate of the origin.</summary>
  public float OriginX;

  /// <summary>The Y coordinate of the X axis.</summary>
  public float BasisXY;

  /// <summary>The Y coordinate of the Y axis.</summary>
  public float BasisYY;

  /// <summary>The Y coordinate of the Z axis.</summary>
  public float BasisZY;

  /// <summary>The Y coordinate of the origin.</summary>
  public float OriginY;

  /// <summary>The Z coordinate of the X axis.</summary>
  public float BasisXZ;

  /// <summary>The Z coordinate of the Y axis.</summary>
  public float BasisYZ;

  /// <summary>The Z coordinate of the Z axis.</summary>
  public float BasisZZ;

  /// <summary>The Z coordinate of the origin.</summary>
  public float OriginZ;

  /// <summary>Converts a Stride world matrix. Its last column, which an affine transform does not use, is ignored.</summary>
  public static InstanceTransform FromMatrix(in Matrix matrix)
    => new() {
      BasisXX = matrix.M11,
      BasisYX = matrix.M21,
      BasisZX = matrix.M31,
      OriginX = matrix.M41,
      BasisXY = matrix.M12,
      BasisYY = matrix.M22,
      BasisZY = matrix.M32,
      OriginY = matrix.M42,
      BasisXZ = matrix.M13,
      BasisYZ = matrix.M23,
      BasisZZ = matrix.M33,
      OriginZ = matrix.M43
    };

  /// <summary>Converts back to a Stride world matrix.</summary>
  public readonly Matrix ToMatrix()
    => new() {
      M11 = BasisXX,
      M21 = BasisYX,
      M31 = BasisZX,
      M41 = OriginX,
      M12 = BasisXY,
      M22 = BasisYY,
      M32 = BasisZY,
      M42 = OriginY,
      M13 = BasisXZ,
      M23 = BasisYZ,
      M33 = BasisZZ,
      M43 = OriginZ,
      M44 = 1
    };

  /// <summary>The inverse transform, or the default value when there is none: the shaders must not receive NaN.</summary>
  internal readonly InstanceTransform InverseOrDefault() {
    var xx = BasisYY * BasisZZ - BasisZY * BasisYZ;
    var xy = BasisZY * BasisXZ - BasisXY * BasisZZ;
    var xz = BasisXY * BasisYZ - BasisYY * BasisXZ;
    var scale = 1 / (BasisXX * xx + BasisYX * xy + BasisZX * xz);
    if (!float.IsFinite(scale)) {
      return default;
    }

    var inverse = new InstanceTransform {
      BasisXX = xx * scale,
      BasisYX = (BasisZX * BasisYZ - BasisYX * BasisZZ) * scale,
      BasisZX = (BasisYX * BasisZY - BasisZX * BasisYY) * scale,
      BasisXY = xy * scale,
      BasisYY = (BasisXX * BasisZZ - BasisZX * BasisXZ) * scale,
      BasisZY = (BasisZX * BasisXY - BasisXX * BasisZY) * scale,
      BasisXZ = xz * scale,
      BasisYZ = (BasisYX * BasisXZ - BasisXX * BasisYZ) * scale,
      BasisZZ = (BasisXX * BasisYY - BasisYX * BasisXY) * scale
    };
    inverse.OriginX = -(inverse.BasisXX * OriginX + inverse.BasisYX * OriginY + inverse.BasisZX * OriginZ);
    inverse.OriginY = -(inverse.BasisXY * OriginX + inverse.BasisYY * OriginY + inverse.BasisZY * OriginZ);
    inverse.OriginZ = -(inverse.BasisXZ * OriginX + inverse.BasisYZ * OriginY + inverse.BasisZZ * OriginZ);
    return inverse;
  }
}

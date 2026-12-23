// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.InteropServices;
using Godot;

namespace Roxy.Entities.Godot;

/// <summary>
///   The transform of one instance, laid out as Godot expects it in the buffer of a 3D <see cref="MultiMesh" />.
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

  /// <summary>Converts a Godot transform.</summary>
  public static InstanceTransform FromTransform(in Transform3D transform) {
    // The rows of a basis already hold one coordinate of the three axes, which is the order of the buffer.
    var basis = transform.Basis;
    var origin = transform.Origin;
    return new InstanceTransform {
      BasisXX = basis.Row0.X,
      BasisYX = basis.Row0.Y,
      BasisZX = basis.Row0.Z,
      OriginX = origin.X,
      BasisXY = basis.Row1.X,
      BasisYY = basis.Row1.Y,
      BasisZY = basis.Row1.Z,
      OriginY = origin.Y,
      BasisXZ = basis.Row2.X,
      BasisYZ = basis.Row2.Y,
      BasisZZ = basis.Row2.Z,
      OriginZ = origin.Z
    };
  }

  /// <summary>Converts back to a Godot transform.</summary>
  public readonly Transform3D ToTransform()
    => new(new Basis(new Vector3(BasisXX, BasisXY, BasisXZ), new Vector3(BasisYX, BasisYY, BasisYZ),
      new Vector3(BasisZX, BasisZY, BasisZZ)), new Vector3(OriginX, OriginY, OriginZ));
}

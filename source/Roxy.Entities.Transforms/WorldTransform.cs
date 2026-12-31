// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Numerics;

namespace Roxy.Entities.Transforms;

/// <summary>
///   Where the entity is in the world, computed by <see cref="TransformSystem" /> from its <see cref="LocalTransform" />
///   and its parents. The application adds it next to <see cref="LocalTransform" /> and then only reads it. It is zero
///   until the system runs, and means nothing while the entity has no <see cref="LocalTransform" />.
/// </summary>
[Component]
public struct WorldTransform : IComponent {
  /// <summary>
  ///   The matrix, with the convention of <see cref="System.Numerics" />: vectors are rows, and the translation is in the
  ///   fourth row. Its fourth column is always 0, 0, 0, 1.
  /// </summary>
  public Matrix4x4 Value;
}

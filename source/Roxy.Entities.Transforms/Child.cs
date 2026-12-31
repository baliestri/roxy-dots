// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.Transforms;

/// <summary>
///   One child of the entity, in no particular order. <see cref="TransformSystem" /> keeps the buffer in agreement with
///   the <see cref="Parent" /> of every entity, adds it with the first child, and removes it with the last one. The
///   application only reads it.
/// </summary>
[BufferElement]
public struct Child : IBufferElement, ICleanupComponent {
  /// <summary>The child.</summary>
  public Entity Value;
}

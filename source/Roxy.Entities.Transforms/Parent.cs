// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.Transforms;

/// <summary>
///   Attaches the entity to another one. The application adds it to attach, sets it to move the entity to another parent,
///   and removes it to detach. Everything else follows when <see cref="TransformSystem" /> runs.
/// </summary>
[Component]
public struct Parent : IComponent {
  /// <summary>
  ///   The parent, which must be of the same World. The default value means no parent, and the system removes the component.
  /// </summary>
  public Entity Value;
}

// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.Transforms;

/// <summary>
///   The parent whose <see cref="Child" /> buffer has the entity, as of the last run of the system. It outlives the
///   entity,
///   so that a destroyed child can still be taken out of that buffer.
/// </summary>
[Component]
internal struct AttachedTo : ICleanupComponent {
  internal Entity Value;
}

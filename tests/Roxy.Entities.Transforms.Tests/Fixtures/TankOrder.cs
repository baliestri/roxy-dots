// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.Transforms.Tests.Fixtures;

/// <summary>Asks a system for a tank with a turret and a weapon.</summary>
[Component]
internal struct TankOrder : IComponent {
  internal float Position;
}

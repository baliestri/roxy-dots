// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Numerics;

namespace Roxy.Entities.AotSmoke;

internal static class SmokeComponents {
  [Component]
  internal struct Position(Vector3 value) : IComponent {
    public Vector3 Value = value;
  }

  [Component]
  internal struct Value<T>(T data) : IComponent
    where T : unmanaged {
    public T Data = data;
  }

  [Component]
  internal struct Constructed() : IComponent {
    public readonly int Value = 42;
  }

  [Tag]
  internal readonly struct Player : IComponent;

  [Component]
  internal struct Velocity(Vector3 value) : IComponent {
    public Vector3 Value = value;
  }

  [Component]
  internal struct Health(int value) : IComponent {
    public int Value = value;
  }

  /// <summary>Absorbs damage while enabled; it is disabled, not removed, when it breaks.</summary>
  [Component]
  internal struct Shield(int absorbed) : IEnableableComponent {
    public int Absorbed = absorbed;
  }
}

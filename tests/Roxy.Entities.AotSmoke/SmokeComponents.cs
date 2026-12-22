// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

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

  /// <summary>Holds handles in every way generated code reaches differently.</summary>
  [Component]
  [StructLayout(LayoutKind.Sequential)]
  internal struct Squad(Entity leader) : IComponent {
    private Entity _leader = leader;
    private Entity? _deputy = leader;
    private Members _members = Members.Of(leader);
    private Boxed<Entity> _boxed = new(leader);

    private Entity Scout { get; } = leader;

    internal readonly bool AllAre(Entity entity)
      => _leader == entity && _deputy == entity && _members[2] == entity && _boxed.Data == entity && Scout == entity;
  }

  [InlineArray(3)]
  internal struct Members {
    private Entity _first;

    internal static Members Of(Entity entity) {
      var members = default(Members);
      members[2] = entity;
      return members;
    }
  }

  internal readonly record struct Boxed<T>(T Data) where T : unmanaged;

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

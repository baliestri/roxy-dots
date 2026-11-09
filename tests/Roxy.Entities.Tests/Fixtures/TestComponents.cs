// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under zlib license.
// See the LICENSE file in the repository root for full license text.

using System.Numerics;

namespace Roxy.Entities.Tests.Fixtures;

internal static class TestComponents {
  internal static Runtime CreateRuntime()
    => new RuntimeBuilder()
      .RegisterComponent<Position>(nameof(Position))
      .RegisterComponent<Velocity>(nameof(Velocity))
      .RegisterComponent<Health>(nameof(Health))
      .RegisterTag<Player>(nameof(Player))
      .RegisterComponent<Constructed>(nameof(Constructed))
      .RegisterComponent<Oversized>(nameof(Oversized))
      .Build();

  [Component]
  internal struct Position(Vector3 value) : IComponent {
    public Vector3 Value = value;
  }

  [Component]
  internal struct Velocity(Vector3 value) : IComponent {
    public Vector3 Value = value;
  }

  [Component]
  internal struct Health(int value) : IComponent {
    public int Value = value;
  }

  [Tag]
  internal readonly struct Player : IComponent;

  [Component]
  internal struct Constructed() : IComponent {
    public int Value = 42;
  }

  [Component]
  internal unsafe struct Oversized : IComponent {
    public fixed byte Data[16384];
  }

  [Component]
  internal struct Value<T>(T data) : IComponent
    where T : unmanaged {
    public T Data = data;
  }
}

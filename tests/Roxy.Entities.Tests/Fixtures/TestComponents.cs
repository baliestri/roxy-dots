// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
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
    public readonly int Value = 42;
  }

  [Component]
  internal unsafe struct Oversized : IComponent {
    [SuppressMessage("ReSharper", "UnusedMember.Global",
      Justification = "The fixed buffer defines the real CLR size used to test oversized component rejection.")]
    public fixed byte Data[16384];
  }

  [Component]
  internal struct Value<T>(T data) : IComponent
    where T : unmanaged {
    [SuppressMessage("ReSharper", "UnusedMember.Global",
      Justification = "The field defines the CLR layout of closed generic types used by registry metadata tests.")]
    public T Data = data;
  }
}

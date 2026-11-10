// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under zlib license.
// See the LICENSE file in the repository root for full license text.

using System.Numerics;

namespace Roxy.Entities.CodeAnalysis.Tests.Fixtures;

/// <summary>Real declarations compiled with the generator; the test module registers them.</summary>
internal static class GeneratedComponents {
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

  [Tag]
  internal readonly struct Frozen : IComponent;

  [Component]
  internal struct Value<T>(T data) : IComponent
    where T : unmanaged {
    public T Data = data;
  }
}

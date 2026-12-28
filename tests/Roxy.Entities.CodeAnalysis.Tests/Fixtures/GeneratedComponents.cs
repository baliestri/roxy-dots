// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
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

  /// <summary>A component with data that can be disabled per entity.</summary>
  [Component]
  internal struct Stunned(float seconds) : IEnableableComponent {
    public float Seconds = seconds;
  }

  /// <summary>A tag that can be disabled per entity.</summary>
  [Tag]
  internal readonly struct Visible : IEnableableComponent;

  [Component]
  internal struct Value<T>(T data) : IComponent
    where T : unmanaged {
    public T Data = data;
  }

  /// <summary>An element that gives the capacity of its buffer.</summary>
  [BufferElement(InlineCapacity = 2)]
  [SuppressMessage("ReSharper", "NotAccessedPositionalProperty.Global",
    Justification = "Tests compare elements through record equality.")]
  internal readonly record struct Waypoint(int Value) : IBufferElement;

  /// <summary>An element with the default capacity, and a handle to map.</summary>
  [BufferElement]
  [SuppressMessage("ReSharper", "NotAccessedPositionalProperty.Global",
    Justification = "Tests compare elements through record equality.")]
  internal readonly record struct Follower(Entity Target) : IBufferElement;
}

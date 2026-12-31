// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Numerics;

namespace Roxy.Entities.Benchmarks;

internal static class BenchmarkComponents {
  // Public chunk layout rules from the storage spec: 16-byte entity column, columns aligned to 64, 16 KiB payload.
  private const int PAYLOAD_BYTES = 16384;
  private const int ALIGNMENT = 64;
  private const int ENTITY_BYTES = 16;
  private const int VECTOR_BYTES = 12;

  /// <summary>Entities per chunk for the Position + Velocity archetype, derived from the public layout rules.</summary>
  internal static int PositionVelocityCapacity { get; } = ComputeCapacity();

  /// <summary>A runtime with the benchmark components, lent <paramref name="workers" /> when a pool is given.</summary>
  internal static Runtime CreateRuntime(WorkerPool? workers = null) {
    var builder = new RuntimeBuilder()
      .RegisterComponent<Position>(nameof(Position))
      .RegisterComponent<Velocity>(nameof(Velocity))
      .RegisterComponent<Health>(nameof(Health))
      .RegisterComponent<Drive>(nameof(Drive));
    return (workers is null ? builder : builder.UseWorkers(workers)).Build();
  }

  private static int ComputeCapacity() {
    var capacity = 0;
    for (var candidate = 1; candidate <= PAYLOAD_BYTES / ENTITY_BYTES; candidate++) {
      var cursor = (long)candidate * ENTITY_BYTES;
      for (var column = 0; column < 2; column++) cursor = AlignUp(cursor) + (long)candidate * VECTOR_BYTES;
      if (cursor > PAYLOAD_BYTES) {
        break;
      }

      capacity = candidate;
    }

    return capacity;
  }

  private static long AlignUp(long value)
    => value + ALIGNMENT - 1 & ~(long)(ALIGNMENT - 1);

  [Component]
  internal struct Position(Vector3 value) : IComponent {
    public Vector3 Value = value;
  }

  [Component]
  internal struct Velocity(Vector3 value) : IComponent {
    public Vector3 Value = value;
  }

  /// <summary>The same data as <see cref="Velocity" />, in a type that can be disabled per entity.</summary>
  [Component]
  internal struct Drive(Vector3 value) : IEnableableComponent {
    public Vector3 Value = value;
  }

  [Component]
  internal struct Health(int value) : IComponent {
    public readonly int Value = value;
  }

  /// <summary>Holds a handle, so recording it looks for a reference.</summary>
  [Component]
  internal struct Link(Entity target) : IComponent {
    public Entity Target = target;
  }
}

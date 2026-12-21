// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using static Roxy.Entities.CodeAnalysis.Tests.Fixtures.ParallelSystems;

namespace Roxy.Entities.CodeAnalysis.Tests.Fixtures;

/// <summary>
///   Real systems for a concurrent group; their runners and their access declarations are generated code. Shift
///   and Bloom write different components and both only read <see cref="Boost" />, so they share a batch only if
///   the generated runners borrow that resource for reading.
/// </summary>
[SuppressMessage("ReSharper", "MemberCanBePrivate.Global",
  Justification = "Execute is the kernel contract a consumer declares; it stays public as in the documented form.")]
internal static partial class ConcurrentGroupSystems {
  /// <summary>Moves positions by velocities and the boost.</summary>
  [System]
  internal readonly partial struct ShiftSystem : ISystem {
    public void Execute(ref Position position, in Velocity velocity, [Resource] in Boost boost)
      => position.Value += velocity.Value + new Vector3(boost.Value, 0, 0);
  }

  /// <summary>Heals by the boost, and records a new entity for every health that reaches a multiple of five.</summary>
  [System]
  internal readonly partial struct BloomSystem : ISystem {
    public void Execute(ref Health health, [Resource] in Boost boost, CommandBuffer commands) {
      health.Value += boost.Value;
      if (health.Value % 5 == 0) {
        commands.Add(commands.Create(), new Health(-health.Value));
      }
    }
  }

  /// <summary>Records, on several threads, an entity for every enabled stun.</summary>
  [System]
  [Parallel]
  internal readonly partial struct EchoSystem : ISystem {
    public void Execute(in Stunned stunned, CommandBuffer commands)
      => commands.Add(commands.Create(), new Health(1000 + (int)stunned.Seconds));
  }

  /// <summary>Doubles velocities, so it waits for <see cref="ShiftSystem" />, which reads them.</summary>
  [System]
  internal readonly partial struct SpeedSystem : ISystem {
    public void Execute(ref Velocity velocity)
      => velocity.Value *= 2;
  }
}

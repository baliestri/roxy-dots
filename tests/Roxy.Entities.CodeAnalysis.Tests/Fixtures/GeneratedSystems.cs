// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;

namespace Roxy.Entities.CodeAnalysis.Tests.Fixtures;

/// <summary>Real systems compiled with the generator; their runners are generated code.</summary>
[SuppressMessage("ReSharper", "MemberCanBePrivate.Global",
  Justification = "Execute is the kernel contract a consumer declares; it stays public as in the documented form.")]
internal static partial class GeneratedSystems {
  internal readonly struct DeltaTime(float value) {
    public readonly float Value = value;
  }

  /// <summary>Write and read columns, one input and immutable configuration.</summary>
  [System]
  internal readonly partial struct MovementSystem(float scale) : ISystem {
    public void Execute(ref Position position, in Velocity velocity, [Input] in DeltaTime delta)
      => position.Value += velocity.Value * delta.Value * scale;
  }

  /// <summary>Entity by value, tag filters and two inputs of the same type, one of them a component type.</summary>
  [System]
  [WithAll<Player>]
  [WithNone<Frozen>]
  internal readonly partial struct TagPlayersSystem : ISystem {
    public void Execute(Entity entity, ref Health health, [Input] in Health bonus, [Input] in Health penalty)
      => health.Value = (int)entity.Index + bonus.Value - penalty.Value;
  }

  /// <summary>Read-only column; the configuration holds a reference the kernel accumulates into.</summary>
  [System]
  internal readonly partial struct SumHealthSystem(long[] total) : ISystem {
    public void Execute(in Health health)
      => total[0] += health.Value;
  }

  /// <summary>No columns at all: selection comes only from the Any group, and Entity is taken by <c>in</c>.</summary>
  [System]
  [WithAny<Position>]
  [WithAny<Health>]
  internal readonly partial struct CountSystem(int[] count) : ISystem {
    public void Execute(in Entity entity, [Input] in DeltaTime step)
      => count[0] += entity.Generation > 0 ? (int)step.Value : 0;
  }

  [System]
  internal readonly partial struct ThrowingSystem : ISystem {
    public void Execute(ref Health health) {
      health.Value++;
      if (health.Value == 3) {
        throw new InvalidOperationException("kernel failure");
      }
    }
  }
}

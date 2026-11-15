// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under zlib license.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;

namespace Roxy.Entities.CodeAnalysis.Tests.Fixtures;

/// <summary>
///   Real systems in pairs: the same kernel once as it always ran and once marked to run its chunks on several
///   threads. Their runners are generated code, and a test runs both over equal Worlds and compares the result.
/// </summary>
[SuppressMessage("ReSharper", "MemberCanBePrivate.Global",
  Justification = "Execute is the kernel contract a consumer declares; it stays public as in the documented form.")]
internal static partial class ParallelSystems {
  private static void Grow(Entity entity, ref Health health, int step, int boost, int scale)
    => health.Value += (step + boost) * scale + (int)entity.Generation;

  private static void Mix(ref Health health, OptionalRead<Velocity> velocity, OptionalWrite<Position> position) {
    health.Value += velocity.HasValue ? 100 : 1;
    if (!position.HasValue) {
      return;
    }

    position.Value.Value.X += health.Value;
    health.Value += 1000;
  }

  private static void Shake(ref Health health, OptionalRead<Stunned> stunned)
    => health.Value += stunned.HasValue ? 10 + (int)stunned.Value.Seconds : 1;

  internal readonly struct Step(int value) {
    public readonly int Value = value;
  }

  internal struct Boost {
    public int Value;
  }

  /// <summary>Collects what read-only systems see. It is shared by every thread, so it only adds atomically.</summary>
  internal sealed class Tally {
    private long _rows;
    private long _total;

    internal long Rows => Interlocked.Read(ref _rows);
    internal long Total => Interlocked.Read(ref _total);

    internal void Add(int value) {
      Interlocked.Increment(ref _rows);
      Interlocked.Add(ref _total, value);
    }
  }

  /// <summary>A written column, the entity, an input and a resource that is only read.</summary>
  [System]
  internal readonly partial struct GrowSystem(int scale) : ISystem {
    public void Execute(Entity entity, ref Health health, [Input] in Step step, [Resource] in Boost boost)
      => Grow(entity, ref health, step.Value, boost.Value, scale);
  }

  [System]
  [Parallel]
  internal readonly partial struct GrowParallelSystem(int scale) : ISystem {
    public void Execute(Entity entity, ref Health health, [Input] in Step step, [Resource] in Boost boost)
      => Grow(entity, ref health, step.Value, boost.Value, scale);
  }

  /// <summary>Filters on tags and two optional components, one of them written.</summary>
  [System]
  [WithAll<Player>]
  [WithNone<Frozen>]
  internal readonly partial struct MixSystem : ISystem {
    public void Execute(ref Health health, OptionalRead<Velocity> velocity, OptionalWrite<Position> position)
      => Mix(ref health, velocity, position);
  }

  [System]
  [Parallel]
  [WithAll<Player>]
  [WithNone<Frozen>]
  internal readonly partial struct MixParallelSystem : ISystem {
    public void Execute(ref Health health, OptionalRead<Velocity> velocity, OptionalWrite<Position> position)
      => Mix(ref health, velocity, position);
  }

  /// <summary>A required tag and an optional component that can both be disabled per entity.</summary>
  [System]
  [WithAll<Visible>]
  internal readonly partial struct ShakeSystem : ISystem {
    public void Execute(ref Health health, OptionalRead<Stunned> stunned)
      => Shake(ref health, stunned);
  }

  [System]
  [Parallel]
  [WithAll<Visible>]
  internal readonly partial struct ShakeParallelSystem : ISystem {
    public void Execute(ref Health health, OptionalRead<Stunned> stunned)
      => Shake(ref health, stunned);
  }

  /// <summary>Runs only over the chunks whose velocity was written since its previous run.</summary>
  [System]
  [WithChanged<Velocity>]
  internal readonly partial struct FollowSystem : ISystem {
    public void Execute(ref Health health)
      => health.Value++;
  }

  [System]
  [Parallel]
  [WithChanged<Velocity>]
  internal readonly partial struct FollowParallelSystem : ISystem {
    public void Execute(ref Health health)
      => health.Value++;
  }

  /// <summary>Writes nothing in the World; what it reads leaves through the object it was configured with.</summary>
  [System]
  internal readonly partial struct TallySystem(Tally tally) : ISystem {
    public void Execute(in Health health)
      => tally.Add(health.Value);
  }

  [System]
  [Parallel]
  [SuppressMessage("Roxy.Entities", "ROXY0124:Parallel system shares a reference",
    Justification = "The tally is shared on purpose and only adds atomically.")]
  internal readonly partial struct TallyParallelSystem(Tally tally) : ISystem {
    public void Execute(in Health health)
      => tally.Add(health.Value);
  }

  /// <summary>Doubles every health; scheduled after <see cref="RaiseParallelSystem" />, the order shows.</summary>
  [System]
  [Parallel]
  [RunAfter<RaiseParallelSystem>]
  internal readonly partial struct DoubleParallelSystem : ISystem {
    public void Execute(ref Health health)
      => health.Value *= 2;
  }

  [System]
  [Parallel]
  internal readonly partial struct RaiseParallelSystem : ISystem {
    public void Execute(ref Health health)
      => health.Value += 3;
  }

  /// <summary>Fails on the entity whose health is the configured value, after writing to the ones before it.</summary>
  [System]
  [Parallel]
  [SuppressMessage("ReSharper", "ParameterOnlyUsedForPreconditionCheck.Local",
    Justification = "Choosing which row fails is all the configuration of this system is for.")]
  internal readonly partial struct TripParallelSystem(int trigger) : ISystem {
    public void Execute(ref Health health) {
      if (health.Value == trigger) {
        throw new InvalidOperationException("Tripped.");
      }

      health.Value = -health.Value;
    }
  }
}

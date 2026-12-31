// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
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

  private static void Spawn(in Health health, CommandBuffer commands) {
    var spawned = commands.Create();
    commands.Add(spawned, new Health(health.Value * 2));
    commands.Add<Frozen>(spawned);
  }

  private static void Pair(in Health health, CommandBuffer commands) {
    var origin = commands.Create();
    commands.Add(origin, new Health(-health.Value));
    var copy = commands.Create();
    commands.Add(copy, new Health(health.Value));
    commands.AddBuffer(copy, [new Follower(commands.Reference(copy)), new Follower(commands.Reference(origin))]);
  }

  private static void Cull(Entity entity, in Health health, CommandBuffer commands, int step, int boost) {
    switch (health.Value % 3) {
      case 0:
        commands.Destroy(entity);
        break;
      case 1:
        commands.Set(entity, new Health(health.Value + step + boost));
        break;
      default:
        commands.Add<Frozen>(entity);
        break;
    }
  }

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

  /// <summary>Records the creation of one entity per player, with components added to what it created.</summary>
  [System]
  [WithAll<Player>]
  internal readonly partial struct SpawnSystem : ISystem {
    public void Execute(in Health health, CommandBuffer commands)
      => Spawn(in health, commands);
  }

  [System]
  [Parallel]
  [WithAll<Player>]
  internal readonly partial struct SpawnParallelSystem : ISystem {
    public void Execute(in Health health, CommandBuffer commands)
      => Spawn(in health, commands);
  }

  /// <summary>Records two entities per player, of which the second refers to the first and to itself.</summary>
  [System]
  [WithAll<Player>]
  internal readonly partial struct PairSystem : ISystem {
    public void Execute(in Health health, CommandBuffer commands)
      => Pair(in health, commands);
  }

  [System]
  [Parallel]
  [WithAll<Player>]
  internal readonly partial struct PairParallelSystem : ISystem {
    public void Execute(in Health health, CommandBuffer commands)
      => Pair(in health, commands);
  }

  /// <summary>Records a destruction, a write or an addition by row, with an input and a resource besides the buffer.</summary>
  [System]
  [WithNone<Frozen>]
  internal readonly partial struct CullSystem : ISystem {
    public void Execute(Entity entity, in Health health, CommandBuffer commands, [Input] in Step step,
      [Resource] in Boost boost)
      => Cull(entity, in health, commands, step.Value, boost.Value);
  }

  [System]
  [Parallel]
  [WithNone<Frozen>]
  internal readonly partial struct CullParallelSystem : ISystem {
    public void Execute(Entity entity, in Health health, CommandBuffer commands, [Input] in Step step,
      [Resource] in Boost boost)
      => Cull(entity, in health, commands, step.Value, boost.Value);
  }

  /// <summary>Writes a column and records the disabling of a component of the same entity.</summary>
  [System]
  [WithAll<Stunned>]
  internal readonly partial struct CalmSystem : ISystem {
    public void Execute(Entity entity, ref Health health, CommandBuffer commands) {
      health.Value += 5;
      commands.SetEnabled<Stunned>(entity, false);
    }
  }

  [System]
  [Parallel]
  [WithAll<Stunned>]
  internal readonly partial struct CalmParallelSystem : ISystem {
    public void Execute(Entity entity, ref Health health, CommandBuffer commands) {
      health.Value += 5;
      commands.SetEnabled<Stunned>(entity, false);
    }
  }

  /// <summary>Records the destruction of every entity and fails on the one whose health is the configured value.</summary>
  [System]
  [Parallel]
  [SuppressMessage("ReSharper", "ParameterOnlyUsedForPreconditionCheck.Local",
    Justification = "Choosing which row fails is all the configuration of this system is for.")]
  internal readonly partial struct TripRecordingParallelSystem(int trigger) : ISystem {
    public void Execute(Entity entity, in Health health, CommandBuffer commands) {
      commands.Destroy(entity);
      if (health.Value == trigger) {
        throw new InvalidOperationException("Tripped.");
      }
    }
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

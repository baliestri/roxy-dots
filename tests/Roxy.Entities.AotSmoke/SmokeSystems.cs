// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using static Roxy.Entities.AotSmoke.SmokeComponents;

namespace Roxy.Entities.AotSmoke;

/// <summary>Systems whose runners are generated at build time.</summary>
[SuppressMessage("ReSharper", "MemberCanBePrivate.Global",
  Justification = "Execute is the kernel contract a consumer declares; it stays public as in the documented form.")]
internal static partial class SmokeSystems {
  internal readonly struct Step(float value) {
    public readonly float Value = value;
  }

  [System]
  internal readonly partial struct MoveSystem(float scale) : ISystem {
    public void Execute(ref Position position, in Velocity velocity, [Input] in Step step)
      => position.Value += velocity.Value * step.Value * scale;
  }

  [System]
  [WithAll<Player>]
  [WithNone<Constructed>]
  internal readonly partial record struct HealPlayersSystem : ISystem {
    public void Execute(Entity entity, ref Health health, [Input] in Health amount)
      => health.Value += amount.Value + (entity.Generation > 0 ? 0 : 1000);
  }

  [System]
  internal readonly partial struct SumValuesSystem(long[] total) : ISystem {
    public void Execute(in Value<int> value)
      => total[0] += value.Data;
  }

  internal struct SpawnSettings {
    public int Health;
  }

  internal struct SpawnStatistics {
    public long Spawned;
  }

  /// <summary>
  ///   Spawns one entity per selected row. A system cannot change the World while it runs, so it records the
  ///   creation; it reads one resource and writes another.
  /// </summary>
  [System]
  [WithAll<Player>]
  [WithNone<Constructed>]
  internal readonly partial struct SpawnSystem(CommandBuffer commands) : ISystem {
    public void Execute(in Position position, [Resource] in SpawnSettings settings,
      [Resource] ref SpawnStatistics statistics) {
      var spawned = commands.Create();
      commands.Add(spawned, new Health(settings.Health));
      commands.Add(spawned, new Position(position.Value));
      statistics.Spawned++;
    }
  }

  internal struct Drift {
    public Vector3 Value;
  }

  internal struct Census {
    public long Positions;
  }

  /// <summary>Spawns one entity per player into the buffer of its group; the schedule plays it back.</summary>
  [System]
  [WithAll<Player>]
  internal readonly partial struct ScheduledSpawnSystem : ISystem {
    public void Execute(in Position position, [Resource] in SpawnSettings settings, CommandBuffer commands) {
      var spawned = commands.Create();
      commands.Add(spawned, new Position(position.Value));
      commands.Add(spawned, new Health(settings.Health));
    }
  }

  /// <summary>Moves every position by a resource the application updates before each run.</summary>
  [System]
  internal readonly partial struct DriftSystem : ISystem {
    public void Execute(ref Position position, [Resource] in Drift drift)
      => position.Value += drift.Value;
  }

  internal struct Sample {
    public long Sum;
  }

  /// <summary>Adds up the positions once the drift of the run was applied, wherever its group lists it.</summary>
  [System]
  [RunAfter<DriftSystem>]
  internal readonly partial struct SampleSystem : ISystem {
    public void Execute(in Position position, [Resource] ref Sample sample)
      => sample.Sum += (long)position.Value.X;
  }

  internal struct Tracked {
    public long Rows;
  }

  /// <summary>Moves the entities that have a velocity, which is what the tracking system waits for.</summary>
  [System]
  internal readonly partial struct PushSystem : ISystem {
    public void Execute(ref Position position, in Velocity velocity)
      => position.Value += velocity.Value;
  }

  /// <summary>Counts rows only in the chunks whose positions were written since its previous run.</summary>
  [System]
  [WithChanged<Position>]
  internal readonly partial struct TrackSystem : ISystem {
    public void Execute(in Position position, [Resource] ref Tracked tracked)
      => tracked.Rows += position.Value.X >= 0 ? 1 : 0;
  }

  /// <summary>Hits every entity; a shield, when the entity has one and it is enabled, absorbs most of the hit.</summary>
  [System]
  internal readonly partial struct HitSystem : ISystem {
    public void Execute(ref Health health, OptionalWrite<Shield> shield) {
      if (!shield.HasValue) {
        health.Value -= 10;
        return;
      }

      shield.Value.Absorbed += 9;
      health.Value--;
    }
  }

  /// <summary>Breaks the shields that absorbed enough, by disabling them through the buffer of the group.</summary>
  [System]
  internal readonly partial struct BreakSystem : ISystem {
    public void Execute(Entity entity, in Shield shield, CommandBuffer commands) {
      if (shield.Absorbed >= 18) {
        commands.SetEnabled<Shield>(entity, false);
      }
    }
  }

  /// <summary>Moves every entity that has a velocity, with the chunks spread over the workers of the runtime.</summary>
  [System]
  [Parallel]
  internal readonly partial struct GlideSystem(float scale) : ISystem {
    public void Execute(ref Position position, in Velocity velocity, [Resource] in Drift drift)
      => position.Value += velocity.Value * scale + drift.Value;
  }

  /// <summary>What a system that only reads leaves behind. Every thread adds to it, so it only adds atomically.</summary>
  internal sealed class Audit {
    private long _rows;
    private long _total;

    internal long Rows => Interlocked.Read(ref _rows);
    internal long Total => Interlocked.Read(ref _total);

    internal void Add(float value) {
      Interlocked.Increment(ref _rows);
      Interlocked.Add(ref _total, (long)value);
    }
  }

  /// <summary>Reads every position on several threads at once, after the glide of the same group.</summary>
  [System]
  [Parallel]
  [RunAfter<GlideSystem>]
  [SuppressMessage("Roxy.Entities", "ROXY0124:Parallel system shares a reference",
    Justification = "The audit is shared on purpose and only adds atomically.")]
  internal readonly partial struct AuditSystem(Audit audit) : ISystem {
    public void Execute(in Position position)
      => audit.Add(position.Value.X);
  }

  /// <summary>Records, on several threads, the creation of one entity for each position, linked to itself.</summary>
  [System]
  [Parallel]
  internal readonly partial struct SproutSystem : ISystem {
    public void Execute(in Position position, CommandBuffer commands) {
      var sprout = commands.Create();
      commands.Add(sprout, new Health((int)position.Value.X));
      commands.Add(sprout, new Link(commands.Reference(sprout)));
    }
  }

  /// <summary>Records, on several threads, the destruction of every entity whose health reached the threshold.</summary>
  [System]
  [Parallel]
  internal readonly partial struct WiltSystem(int threshold) : ISystem {
    public void Execute(Entity entity, in Health health, CommandBuffer commands) {
      if (health.Value >= threshold) {
        commands.Destroy(entity);
      }
    }
  }

  internal struct Speedometer {
    public long Rows;
  }

  /// <summary>Raises positions; in a concurrent group it shares a batch with the two that follow.</summary>
  [System]
  internal readonly partial struct RiseSystem : ISystem {
    public void Execute(ref Position position)
      => position.Value.X += 1;
  }

  /// <summary>Mends health, and records a new entity for every tenth health it mends.</summary>
  [System]
  internal readonly partial struct MendSystem : ISystem {
    public void Execute(ref Health health, CommandBuffer commands) {
      health.Value++;
      if (health.Value % 10 == 0) {
        commands.Add(commands.Create(), new Value<int>(health.Value));
      }
    }
  }

  /// <summary>Counts velocities into a resource; it touches nothing the others write.</summary>
  [System]
  internal readonly partial struct ClockSystem : ISystem {
    public void Execute(in Velocity velocity, [Resource] ref Speedometer speedometer)
      => speedometer.Rows += velocity.Value.X > 0 ? 1 : 0;
  }

  /// <summary>Writes positions too, so it runs in a batch of its own after the rise.</summary>
  [System]
  internal readonly partial struct StretchSystem : ISystem {
    public void Execute(ref Position position)
      => position.Value.X *= 2;
  }

  /// <summary>Counts the entities that have a position; it has no column and only writes a resource.</summary>
  [System]
  [WithAll<Position>]
  internal readonly partial struct CensusSystem : ISystem {
    public void Execute([Resource] ref Census census)
      => census.Positions++;
  }

  /// <summary>Takes one health from the target of every row that has any.</summary>
  [System]
  internal readonly partial struct SiphonSystem : ISystem {
    public void Execute(in Link link, ref Velocity taken, WriteLookup<Health> healths) {
      var found = healths.Find(link.Target);
      if (found.HasValue) {
        found.Value.Value--;
        taken.Value += Vector3.UnitX;
      }
    }
  }

  /// <summary>Records the health of the target of every row and whether it is a player, on several threads.</summary>
  [System]
  [Parallel]
  internal readonly partial struct SurveySystem : ISystem {
    public void Execute(in Link link, ref Position seen, ReadLookup<Health> healths, ReadLookup<Player> players) {
      var found = healths.Find(link.Target);
      seen.Value.X = found.HasValue ? found.Value.Value : 0;
      seen.Value.Y = players.Has(link.Target) ? 1 : 0;
    }
  }
}

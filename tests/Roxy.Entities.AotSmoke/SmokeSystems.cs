// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under zlib license.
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
  internal readonly partial struct HealPlayersSystem : ISystem {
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
      commands.Add(spawned, new Position(position.Value));
      commands.Add(spawned, new Health(settings.Health));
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

  /// <summary>Counts the entities that have a position; it has no column and only writes a resource.</summary>
  [System]
  [WithAll<Position>]
  internal readonly partial struct CensusSystem : ISystem {
    public void Execute([Resource] ref Census census)
      => census.Positions++;
  }
}

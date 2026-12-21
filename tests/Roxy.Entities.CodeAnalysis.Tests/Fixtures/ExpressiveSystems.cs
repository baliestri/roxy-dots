// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using System.Numerics;

namespace Roxy.Entities.CodeAnalysis.Tests.Fixtures;

/// <summary>Real systems that use optional components and change filters; their runners are generated code.</summary>
[SuppressMessage("ReSharper", "MemberCanBePrivate.Global",
  Justification = "Execute is the kernel contract a consumer declares; it stays public as in the documented form.")]
internal static partial class ExpressiveSystems {
  /// <summary>A written column next to a component the entity may not have.</summary>
  [System]
  internal readonly partial struct DamageSystem : ISystem {
    public void Execute(ref Health health, OptionalRead<Position> cover)
      => health.Value -= cover.HasValue ? 1 + (int)cover.Value.Value.X : 10;
  }

  /// <summary>An optional component written through its reference while every column is read only.</summary>
  [System]
  internal readonly partial struct PushSystem : ISystem {
    public void Execute(in Health health, OptionalWrite<Velocity> velocity) {
      if (velocity.HasValue) {
        velocity.Value.Value += new Vector3(health.Value);
      }
    }
  }

  /// <summary>Nothing is required: the system runs once for every entity of the World.</summary>
  [System]
  internal readonly partial struct CensusSystem : ISystem {
    public void Execute(OptionalRead<Health> health, [Resource] ref ResourceSystems.Tally tally) {
      tally.Rows++;
      tally.Sum += health.HasValue ? health.Value.Value : 0;
    }
  }

  /// <summary>Counts in Health how often it ran for an entity, and only runs where Position was written.</summary>
  [System]
  [WithChanged<Position>]
  internal readonly partial struct BoundsSystem : ISystem {
    public void Execute(in Position position, ref Health health)
      => health.Value += position.Value.X >= 0 ? 1 : 100;
  }

  /// <summary>Writes Position, so a system that waits for its change runs afterwards.</summary>
  [System]
  internal readonly partial struct DriftSystem : ISystem {
    public void Execute(ref Position position)
      => position.Value.X++;
  }

  /// <summary>Writes the very component whose change it waits for.</summary>
  [System]
  [WithChanged<Health>]
  internal readonly partial struct RegenSystem : ISystem {
    public void Execute(ref Health health)
      => health.Value++;
  }

  /// <summary>Waits for a component that is no parameter of Execute, which also requires it.</summary>
  [System]
  [WithChanged<Velocity>]
  internal readonly partial struct WakeSystem : ISystem {
    public void Execute(ref Health health)
      => health.Value++;
  }

  /// <summary>An optional component mixed with every other kind of parameter.</summary>
  [System]
  [WithAll<Position>]
  internal readonly partial struct EquipSystem : ISystem {
    public void Execute(Entity entity, OptionalWrite<Health> health, [Resource] in ResourceSystems.Gravity gravity,
      CommandBuffer commands, [Input] in Health bonus) {
      if (health.HasValue) {
        health.Value.Value += bonus.Value + (int)gravity.Y;
      }
      else {
        commands.Add(entity, new Health(bonus.Value));
      }
    }
  }
}

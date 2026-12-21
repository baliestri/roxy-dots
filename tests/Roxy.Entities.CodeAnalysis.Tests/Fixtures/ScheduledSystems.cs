// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;

namespace Roxy.Entities.CodeAnalysis.Tests.Fixtures;

/// <summary>Real systems that record into a command buffer parameter; their runners are generated code.</summary>
[SuppressMessage("ReSharper", "MemberCanBePrivate.Global",
  Justification = "Execute is the kernel contract a consumer declares; it stays public as in the documented form.")]
internal static partial class ScheduledSystems {
  [StructLayout(LayoutKind.Sequential)]
  internal struct SpawnSettings {
    public int Health;
  }

  /// <summary>Records one creation per selected row; the buffer is the last parameter.</summary>
  [System]
  [WithAll<Player>]
  internal readonly partial struct SpawnPerPlayerSystem : ISystem {
    public void Execute(in Position position, CommandBuffer commands)
      => commands.Add(commands.Create(), new Position(position.Value));
  }

  /// <summary>Destroys the entity of the row; the buffer comes after an entity and a column.</summary>
  [System]
  internal readonly partial struct ReapSystem : ISystem {
    public void Execute(Entity entity, in Health health, CommandBuffer commands) {
      if (health.Value <= 0) {
        commands.Destroy(entity);
      }
    }
  }

  /// <summary>The buffer sits between a resource and an input, which fixes its place in Run.</summary>
  [System]
  internal readonly partial struct SpawnScaledSystem : ISystem {
    public void Execute(in Position position, [Resource] in SpawnSettings settings, CommandBuffer commands,
      [Input] in Health bonus)
      => commands.Add(commands.Create(), new Health(settings.Health + bonus.Value + (int)position.Value.X));
  }

  /// <summary>
  ///   Adds its amount plus one to every Health, so the default value and a configured one are both observable
  ///   in a schedule.
  /// </summary>
  [System]
  internal readonly partial struct AddHealthSystem(int amount) : ISystem {
    public void Execute(ref Health health)
      => health.Value += amount + 1;
  }

  /// <summary>Counts the entities that have a Position into a resource, with no column of its own.</summary>
  [System]
  [WithAll<Position>]
  internal readonly partial struct CountPositionsSystem : ISystem {
    public void Execute([Resource] ref ResourceSystems.Tally tally)
      => tally.Rows++;
  }
}

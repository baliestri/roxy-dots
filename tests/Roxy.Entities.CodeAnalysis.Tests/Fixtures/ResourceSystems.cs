// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;

namespace Roxy.Entities.CodeAnalysis.Tests.Fixtures;

/// <summary>Real systems that take World resources; their runners are generated code.</summary>
[SuppressMessage("ReSharper", "MemberCanBePrivate.Global",
  Justification = "Execute is the kernel contract a consumer declares; it stays public as in the documented form.")]
internal static partial class ResourceSystems {
  [StructLayout(LayoutKind.Sequential)]
  internal struct Gravity {
    public float Y;
  }

  [StructLayout(LayoutKind.Sequential)]
  internal struct Tally {
    public long Rows;
    public long Sum;
  }

  /// <summary>A resource read by <c>in</c> next to a written column.</summary>
  [System]
  internal readonly partial struct FallSystem : ISystem {
    public void Execute(ref Velocity velocity, [Resource] in Gravity gravity)
      => velocity.Value.Y += gravity.Y;
  }

  /// <summary>A resource written by <c>ref</c> while every column is read only.</summary>
  [System]
  internal readonly partial struct TallyHealthSystem : ISystem {
    public void Execute(in Health health, [Resource] ref Tally tally) {
      tally.Rows++;
      tally.Sum += health.Value;
    }
  }

  /// <summary>
  ///   Resources mixed with an entity, an input, and a filter. Health is a column, an input, and a resource here:
  ///   three different storages of the same type.
  /// </summary>
  [System]
  [WithAll<Player>]
  internal readonly partial struct BoostPlayersSystem : ISystem {
    public void Execute(Entity entity, ref Health health, [Input] in Health bonus, [Resource] in Health floor,
      [Resource] ref Tally tally) {
      health.Value = Math.Max(health.Value + bonus.Value, floor.Value);
      tally.Rows += entity.Generation > 0 ? 1 : 0;
      tally.Sum += health.Value;
    }
  }

  /// <summary>No columns: the selection comes from the filter and the only parameter is a resource.</summary>
  [System]
  [WithAll<Health>]
  internal readonly partial struct CountHealthySystem : ISystem {
    public void Execute([Resource] ref Tally tally)
      => tally.Rows++;
  }
}

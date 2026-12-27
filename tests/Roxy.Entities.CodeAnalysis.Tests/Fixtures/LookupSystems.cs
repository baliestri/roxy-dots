// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;

namespace Roxy.Entities.CodeAnalysis.Tests.Fixtures;

/// <summary>Real systems that reach components of other entities; their runners are generated code.</summary>
[SuppressMessage("ReSharper", "MemberCanBePrivate.Global",
  Justification = "Execute is the kernel contract a consumer declares; it stays public as in the documented form.")]
internal static partial class LookupSystems {
  /// <summary>Names another entity, which is what a lookup follows.</summary>
  [Component]
  internal struct Target(Entity entity) : IComponent {
    public Entity Entity = entity;
  }

  /// <summary>Takes one health from the target of every row, unless the target is stunned.</summary>
  [System]
  internal readonly partial struct DrainSystem : ISystem {
    public void Execute(in Target target, ref Velocity taken, WriteLookup<Health> health,
      ReadLookup<Stunned> stunned) {
      var found = health.Find(target.Entity);
      if (!found.HasValue ||
          stunned.Has(target.Entity)) {
        return;
      }

      found.Value.Value--;
      taken.Value.X++;
    }
  }

  /// <summary>Counts the entities whose health was written since it last ran.</summary>
  [System]
  [WithChanged<Health>]
  internal readonly partial struct WatchSystem : ISystem {
    public void Execute([Resource] ref ResourceSystems.Tally tally)
      => tally.Rows++;
  }

  /// <summary>Copies the health of the target of every row, on several threads.</summary>
  [System]
  [Parallel]
  internal readonly partial struct MirrorSystem : ISystem {
    public void Execute(in Target target, ref Velocity seen, ReadLookup<Health> health) {
      var found = health.Find(target.Entity);
      seen.Value.X = found.HasValue ? found.Value.Value : -1;
    }
  }
}

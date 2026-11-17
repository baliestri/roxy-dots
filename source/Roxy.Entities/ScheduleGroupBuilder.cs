// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Scheduling;

namespace Roxy.Entities;

/// <summary>
///   Collects the systems of one group. They run in the order they are added, except where a system declares that
///   it runs before or after another one of the group.
/// </summary>
public sealed class ScheduleGroupBuilder {
  internal ScheduleGroupBuilder() {
  }

  // One entry per added system. Its factory is only invoked by Build, never while the schedule runs.
  internal List<ScheduleEntry> Entries { get; } = [];

  /// <summary>Adds a system with its default value.</summary>
  public ScheduleGroupBuilder Add<TSystem>() where TSystem : struct, ISchedulable<TSystem>
    => Add(default(TSystem));

  /// <summary>Adds a system with a configured value, copied now. The same type may be added more than once.</summary>
  public ScheduleGroupBuilder Add<TSystem>(in TSystem system) where TSystem : struct, ISchedulable<TSystem> {
    var copy = system;
    Entries.Add(new ScheduleEntry(typeof(TSystem), world => TSystem.Schedule(world, in copy),
      static order => TSystem.DeclareOrder(order)));
    return this;
  }
}

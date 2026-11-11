// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under zlib license.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities;

/// <summary>Collects the systems of one group, in the order they will run.</summary>
public sealed class ScheduleGroupBuilder {
  internal ScheduleGroupBuilder() {
  }

  // One factory per added system. It is only invoked by Build, never while the schedule runs.
  internal List<Func<World, IScheduledSystem>> Factories { get; } = [];

  /// <summary>Adds a system with its default value.</summary>
  public ScheduleGroupBuilder Add<TSystem>() where TSystem : struct, ISchedulable<TSystem>
    => Add(default(TSystem));

  /// <summary>Adds a system with a configured value, copied now. The same type may be added more than once.</summary>
  public ScheduleGroupBuilder Add<TSystem>(in TSystem system) where TSystem : struct, ISchedulable<TSystem> {
    var copy = system;
    Factories.Add(world => TSystem.Schedule(world, in copy));
    return this;
  }
}

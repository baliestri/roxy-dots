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

  /// <summary>Whether the group asked to run at the same time the systems that do not conflict.</summary>
  internal bool Concurrent { get; private set; }

  /// <summary>
  ///   Lets systems of this group that do not conflict run at the same time, on the workers the runtime was lent.
  ///   The group is split, in its final order, into consecutive batches of systems that touch nothing another one
  ///   of the batch writes and declare no order between them; a batch starts when the previous one finished. The
  ///   result is the one of the same group run in sequence. Calling it again does nothing.
  /// </summary>
  public ScheduleGroupBuilder RunConcurrently() {
    Concurrent = true;
    return this;
  }

  /// <summary>Adds a system with its default value.</summary>
  public ScheduleGroupBuilder Add<TSystem>() where TSystem : struct, ISchedulable<TSystem>
    => Add(default(TSystem));

  /// <summary>Adds a system with a configured value, copied now. The same type may be added more than once.</summary>
  public ScheduleGroupBuilder Add<TSystem>(in TSystem system) where TSystem : struct, ISchedulable<TSystem> {
    var copy = system;
    Entries.Add(new ScheduleEntry(typeof(TSystem), world => TSystem.Schedule(world, in copy),
      static order => TSystem.DeclareOrder(order), static access => TSystem.DeclareAccess(access)));
    return this;
  }
}

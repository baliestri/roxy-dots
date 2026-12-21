// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.Scheduling;

/// <summary>One system added to a group, as the builder keeps it until the schedule is built.</summary>
/// <param name="System">The system type, which is the identity order constraints refer to.</param>
/// <param name="Factory">Prepares the system for a World, with the value it was added with.</param>
/// <param name="DeclareOrder">Asks the system type which systems it runs before and after.</param>
/// <param name="DeclareAccess">Asks the system type what it reads and writes.</param>
internal sealed record ScheduleEntry(
  Type System,
  Func<World, IScheduledSystem> Factory,
  Action<ScheduleOrder> DeclareOrder,
  Action<ScheduleAccess> DeclareAccess
);

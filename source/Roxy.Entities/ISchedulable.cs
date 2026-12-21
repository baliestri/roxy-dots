// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities;

/// <summary>
///   Implemented by a system that can be added to a <see cref="Schedule" />. The generator implements it for
///   every declared system that takes no per-run input, because a schedule has no caller to supply one.
/// </summary>
/// <typeparam name="TSelf">The system type itself.</typeparam>
public interface ISchedulable<TSelf>
  where TSelf : struct, ISchedulable<TSelf> {
  /// <summary>
  ///   Prepares the system for <paramref name="world" /> with a copy of <paramref name="system" />. It fails like
  ///   preparing a query does, for example when a component of the system is not registered.
  /// </summary>
  abstract static IScheduledSystem Schedule(World world, in TSelf system);

  /// <summary>
  ///   Declares which systems this one runs before and after in a group. A schedule asks once per system type
  ///   while it is built. The default declares nothing, which leaves the system where it was added. The generator
  ///   implements it from <see cref="RunBeforeAttribute{T}" /> and <see cref="RunAfterAttribute{T}" />.
  /// </summary>
  virtual static void DeclareOrder(ScheduleOrder order) {
  }

  /// <summary>
  ///   Declares what this system reads and writes, which decides whether it may run at the same time as other
  ///   systems of a group that runs concurrently. A schedule asks once per system type while it is built, and only
  ///   for such groups. The default declares unknown access, so the system runs on its own. The generator
  ///   implements it from the parameters of <c>Execute</c>.
  /// </summary>
  virtual static void DeclareAccess(ScheduleAccess access)
    => access.Unknown();
}

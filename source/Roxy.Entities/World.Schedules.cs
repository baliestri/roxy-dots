// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Access;

namespace Roxy.Entities;

public sealed partial class World {
  /// <summary>
  ///   Starts a schedule for this World: systems in ordered groups that the application runs when it wants. A
  ///   World can have several schedules.
  /// </summary>
  public ScheduleBuilder Schedule() {
    EnsureAlive();
    return new ScheduleBuilder(this);
  }

  /// <summary>Fails when any access is active, by taking and releasing the exclusive one.</summary>
  internal void EnsureNoActiveAccess() {
    EnsureAlive();
    _access.Release(_access.Acquire(AccessKind.Structural));
  }
}

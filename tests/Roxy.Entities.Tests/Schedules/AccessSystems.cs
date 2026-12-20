// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.Tests.Schedules;

/// <summary>
///   Systems written by hand that declare what they read and write, so a test can read the batches a concurrent
///   group is split into. Running them does nothing.
/// </summary>
internal static class AccessSystems {
  private readonly static IScheduledSystem _nothing = new Idle();

  // Only their types matter: they are named in declarations, never stored.
  private readonly struct Gravity;

  private readonly struct Wind;

  private sealed class Idle : IScheduledSystem {
    public void Run(CommandBuffer commands) {
    }
  }

  internal readonly struct ReadsPosition : ISystem, ISchedulable<ReadsPosition> {
    public static IScheduledSystem Schedule(World world, in ReadsPosition system)
      => _nothing;

    public static void DeclareAccess(ScheduleAccess access)
      => access.Read<Position>();
  }

  internal readonly struct AlsoReadsPosition : ISystem, ISchedulable<AlsoReadsPosition> {
    public static IScheduledSystem Schedule(World world, in AlsoReadsPosition system)
      => _nothing;

    public static void DeclareAccess(ScheduleAccess access)
      => access.Read<Position>().Read<Velocity>();
  }

  internal readonly struct WritesPosition : ISystem, ISchedulable<WritesPosition> {
    public static IScheduledSystem Schedule(World world, in WritesPosition system)
      => _nothing;

    public static void DeclareAccess(ScheduleAccess access)
      => access.Write<Position>();
  }

  internal readonly struct WritesVelocity : ISystem, ISchedulable<WritesVelocity> {
    public static IScheduledSystem Schedule(World world, in WritesVelocity system)
      => _nothing;

    public static void DeclareAccess(ScheduleAccess access)
      => access.Write<Velocity>().Read<Health>();
  }

  internal readonly struct WritesHealth : ISystem, ISchedulable<WritesHealth> {
    public static IScheduledSystem Schedule(World world, in WritesHealth system)
      => _nothing;

    public static void DeclareAccess(ScheduleAccess access)
      => access.Write<Health>();
  }

  internal readonly struct ReadsGravity : ISystem, ISchedulable<ReadsGravity> {
    public static IScheduledSystem Schedule(World world, in ReadsGravity system)
      => _nothing;

    public static void DeclareAccess(ScheduleAccess access)
      => access.ReadResource<Gravity>().Write<Constructed>();
  }

  internal readonly struct AlsoReadsGravity : ISystem, ISchedulable<AlsoReadsGravity> {
    public static IScheduledSystem Schedule(World world, in AlsoReadsGravity system)
      => _nothing;

    public static void DeclareAccess(ScheduleAccess access)
      => access.ReadResource<Gravity>();
  }

  internal readonly struct WritesGravity : ISystem, ISchedulable<WritesGravity> {
    public static IScheduledSystem Schedule(World world, in WritesGravity system)
      => _nothing;

    public static void DeclareAccess(ScheduleAccess access)
      => access.WriteResource<Gravity>();
  }

  internal readonly struct WritesWind : ISystem, ISchedulable<WritesWind> {
    public static IScheduledSystem Schedule(World world, in WritesWind system)
      => _nothing;

    public static void DeclareAccess(ScheduleAccess access)
      => access.WriteResource<Wind>();
  }

  /// <summary>Declares nothing, so it keeps the default: unknown access.</summary>
  internal readonly struct Undeclared : ISystem, ISchedulable<Undeclared> {
    public static IScheduledSystem Schedule(World world, in Undeclared system)
      => _nothing;
  }

  /// <summary>Touches nothing a test cares about, and declares it runs after <see cref="ReadsPosition" />.</summary>
  internal readonly struct AfterReader : ISystem, ISchedulable<AfterReader> {
    public static IScheduledSystem Schedule(World world, in AfterReader system)
      => _nothing;

    public static void DeclareAccess(ScheduleAccess access)
      => access.Read<Health>();

    public static void DeclareOrder(ScheduleOrder order)
      => order.After<ReadsPosition>();
  }

  /// <summary>Declares it runs before <see cref="ReadsPosition" />; the constraint is the reader's to keep.</summary>
  internal readonly struct BeforeReader : ISystem, ISchedulable<BeforeReader> {
    public static IScheduledSystem Schedule(World world, in BeforeReader system)
      => _nothing;

    public static void DeclareAccess(ScheduleAccess access)
      => access.Read<Health>();

    public static void DeclareOrder(ScheduleOrder order)
      => order.Before<ReadsPosition>();
  }

  /// <summary>Counts how often its access is asked for.</summary>
  internal readonly struct Counted : ISystem, ISchedulable<Counted> {
    internal static int Declarations { get; private set; }

    public static IScheduledSystem Schedule(World world, in Counted system)
      => _nothing;

    public static void DeclareAccess(ScheduleAccess access) {
      Declarations++;
      access.Read<Velocity>();
    }
  }
}

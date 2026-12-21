// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.Tests.Schedules;

/// <summary>
///   Systems written by hand whose declared order cannot always be satisfied. Each one counts in a probe when it
///   is prepared, so a test sees that a schedule that fails to build prepared nothing.
/// </summary>
internal static class UnorderableSystems {
  private static IScheduledSystem Prepare(Probe? probe) {
    (probe ?? throw new InvalidOperationException("An unorderable system needs a probe.")).Prepared++;
    return new Idle();
  }

  /// <summary>Counts the systems that were prepared.</summary>
  internal sealed class Probe {
    internal int Prepared { get; set; }
  }

  private sealed class Idle : IScheduledSystem {
    public void Run(CommandBuffer commands) {
    }
  }

  /// <summary>Runs after <see cref="CycleB" />, which runs after this one.</summary>
  internal readonly struct CycleA(Probe probe) : ISystem, ISchedulable<CycleA> {
    private readonly Probe? _probe = probe;

    public static IScheduledSystem Schedule(World world, in CycleA system)
      => Prepare(system._probe);

    public static void DeclareOrder(ScheduleOrder order)
      => order.After<CycleB>();
  }

  /// <summary>Runs after <see cref="CycleA" />, which runs after this one.</summary>
  internal readonly struct CycleB(Probe probe) : ISystem, ISchedulable<CycleB> {
    private readonly Probe? _probe = probe;

    public static IScheduledSystem Schedule(World world, in CycleB system)
      => Prepare(system._probe);

    public static void DeclareOrder(ScheduleOrder order)
      => order.After<CycleA>();
  }

  /// <summary>First of a ring of three: each runs before the next, and the last before the first.</summary>
  internal readonly struct Ring1(Probe probe) : ISystem, ISchedulable<Ring1> {
    private readonly Probe? _probe = probe;

    public static IScheduledSystem Schedule(World world, in Ring1 system)
      => Prepare(system._probe);

    public static void DeclareOrder(ScheduleOrder order)
      => order.Before<Ring2>();
  }

  /// <summary>Second of the ring.</summary>
  internal readonly struct Ring2(Probe probe) : ISystem, ISchedulable<Ring2> {
    private readonly Probe? _probe = probe;

    public static IScheduledSystem Schedule(World world, in Ring2 system)
      => Prepare(system._probe);

    public static void DeclareOrder(ScheduleOrder order)
      => order.Before<Ring3>();
  }

  /// <summary>Third of the ring, which closes it.</summary>
  internal readonly struct Ring3(Probe probe) : ISystem, ISchedulable<Ring3> {
    private readonly Probe? _probe = probe;

    public static IScheduledSystem Schedule(World world, in Ring3 system)
      => Prepare(system._probe);

    public static void DeclareOrder(ScheduleOrder order)
      => order.Before<Ring1>();
  }

  /// <summary>Runs after the ring without being part of it.</summary>
  internal readonly struct AfterRing(Probe probe) : ISystem, ISchedulable<AfterRing> {
    private readonly Probe? _probe = probe;

    public static IScheduledSystem Schedule(World world, in AfterRing system)
      => Prepare(system._probe);

    public static void DeclareOrder(ScheduleOrder order)
      => order.After<Ring1>();
  }

  /// <summary>Declares that it runs after itself.</summary>
  internal readonly struct Selfish(Probe probe) : ISystem, ISchedulable<Selfish> {
    private readonly Probe? _probe = probe;

    public static IScheduledSystem Schedule(World world, in Selfish system)
      => Prepare(system._probe);

    public static void DeclareOrder(ScheduleOrder order)
      => order.After<Selfish>();
  }

  /// <summary>Declares nothing; other systems place themselves around it.</summary>
  internal readonly struct Anchor(Probe probe) : ISystem, ISchedulable<Anchor> {
    private readonly Probe? _probe = probe;

    public static IScheduledSystem Schedule(World world, in Anchor system)
      => Prepare(system._probe);
  }

  /// <summary>Runs before <see cref="Anchor" />.</summary>
  internal readonly struct BeforeAnchor(Probe probe) : ISystem, ISchedulable<BeforeAnchor> {
    private readonly Probe? _probe = probe;

    public static IScheduledSystem Schedule(World world, in BeforeAnchor system)
      => Prepare(system._probe);

    public static void DeclareOrder(ScheduleOrder order)
      => order.Before<Anchor>();
  }

  /// <summary>Runs after <see cref="Anchor" />.</summary>
  internal readonly struct AfterAnchor(Probe probe) : ISystem, ISchedulable<AfterAnchor> {
    private readonly Probe? _probe = probe;

    public static IScheduledSystem Schedule(World world, in AfterAnchor system)
      => Prepare(system._probe);

    public static void DeclareOrder(ScheduleOrder order)
      => order.After<Anchor>();
  }
}

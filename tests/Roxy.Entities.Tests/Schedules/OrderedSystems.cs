// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.Tests.Schedules;

/// <summary>
///   Systems written by hand that declare where they run in a group. Each one records its label when it runs, so
///   a test reads the order a schedule gave them.
/// </summary>
internal static class OrderedSystems {
  private static IScheduledSystem Recorder(OrderLog? log, string label)
    => new Recording(log ?? throw new InvalidOperationException("An ordered system needs a log."), label);

  /// <summary>What ran, in order. It has a fixed capacity so recording never allocates.</summary>
  internal sealed class OrderLog {
    private readonly string[] _entries = new string[64];
    private int _count;

    internal string[] Entries => _entries[..Math.Min(_count, _entries.Length)];

    internal void Record(string label)
      => _entries[_count++ % _entries.Length] = label;

    internal void Clear()
      => _count = 0;
  }

  private sealed class Recording(OrderLog log, string label) : IScheduledSystem {
    public void Run(CommandBuffer commands)
      => log.Record(label);
  }

  /// <summary>Declares nothing.</summary>
  internal readonly struct Alpha(OrderLog log, string label = nameof(Alpha)) : ISystem, ISchedulable<Alpha> {
    private readonly OrderLog? _log = log;
    private readonly string? _label = label;

    public static IScheduledSystem Schedule(World world, in Alpha system)
      => Recorder(system._log, system._label ?? nameof(Alpha));
  }

  /// <summary>Runs after <see cref="Alpha" />.</summary>
  internal readonly struct Beta(OrderLog log, string label = nameof(Beta)) : ISystem, ISchedulable<Beta> {
    private readonly OrderLog? _log = log;
    private readonly string? _label = label;

    public static IScheduledSystem Schedule(World world, in Beta system)
      => Recorder(system._log, system._label ?? nameof(Beta));

    public static void DeclareOrder(ScheduleOrder order)
      => order.After<Alpha>();
  }

  /// <summary>Runs after <see cref="Beta" />, which makes a chain of three.</summary>
  internal readonly struct Gamma(OrderLog log) : ISystem, ISchedulable<Gamma> {
    private readonly OrderLog? _log = log;

    public static IScheduledSystem Schedule(World world, in Gamma system)
      => Recorder(system._log, nameof(Gamma));

    public static void DeclareOrder(ScheduleOrder order)
      => order.After<Beta>();
  }

  /// <summary>Runs before <see cref="Alpha" />.</summary>
  internal readonly struct Delta(OrderLog log) : ISystem, ISchedulable<Delta> {
    private readonly OrderLog? _log = log;

    public static IScheduledSystem Schedule(World world, in Delta system)
      => Recorder(system._log, nameof(Delta));

    public static void DeclareOrder(ScheduleOrder order)
      => order.Before<Alpha>();
  }

  /// <summary>Declares nothing; with <see cref="Loose2" />, it shows that unrelated systems keep their order.</summary>
  internal readonly struct Loose1(OrderLog log) : ISystem, ISchedulable<Loose1> {
    private readonly OrderLog? _log = log;

    public static IScheduledSystem Schedule(World world, in Loose1 system)
      => Recorder(system._log, nameof(Loose1));
  }

  /// <summary>Declares nothing.</summary>
  internal readonly struct Loose2(OrderLog log) : ISystem, ISchedulable<Loose2> {
    private readonly OrderLog? _log = log;

    public static IScheduledSystem Schedule(World world, in Loose2 system)
      => Recorder(system._log, nameof(Loose2));
  }

  /// <summary>Half of a relation declared from both sides.</summary>
  internal readonly struct Left(OrderLog log) : ISystem, ISchedulable<Left> {
    private readonly OrderLog? _log = log;

    public static IScheduledSystem Schedule(World world, in Left system)
      => Recorder(system._log, nameof(Left));

    public static void DeclareOrder(ScheduleOrder order)
      => order.Before<Right>();
  }

  /// <summary>The other half: the same relation as <see cref="Left" /> declares, seen from here.</summary>
  internal readonly struct Right(OrderLog log) : ISystem, ISchedulable<Right> {
    private readonly OrderLog? _log = log;

    public static IScheduledSystem Schedule(World world, in Right system)
      => Recorder(system._log, nameof(Right));

    public static void DeclareOrder(ScheduleOrder order)
      => order.After<Left>();
  }

  /// <summary>Never added to a schedule; it only exists to be named by a constraint.</summary>
  private readonly struct Missing : ISystem;

  /// <summary>Names a system that no schedule contains, and counts how often its order is asked for.</summary>
  internal readonly struct Lonely(OrderLog log) : ISystem, ISchedulable<Lonely> {
    private readonly OrderLog? _log = log;

    internal static int Declarations { get; private set; }

    public static IScheduledSystem Schedule(World world, in Lonely system)
      => Recorder(system._log, nameof(Lonely));

    public static void DeclareOrder(ScheduleOrder order) {
      Declarations++;
      order.After<Missing>().Before<Missing>().After<Alpha>();
    }
  }
}

// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Numerics;
using System.Runtime.InteropServices;

namespace Roxy.Entities.Tests.Schedules;

/// <summary>
///   Systems written by hand that do real work through prepared queries, resources and the buffer of their
///   group, and declare what they touch, so a concurrent group can be compared with the same group in sequence.
/// </summary>
internal static class ConcurrentSystems {
  [StructLayout(LayoutKind.Sequential)]
  internal struct Tally {
    public long Rows;
    public long Sum;
  }

  /// <summary>Lets a test see that systems ran at the same time, and make one of them fail.</summary>
  internal sealed class Probe {
    private readonly ManualResetEventSlim _met = new();

    internal int MissedRendezvous;
    internal int Started;
    private int _inside;

    /// <summary>The health value whose row makes <see cref="Heal" /> throw; none by default.</summary>
    internal int Trip { get; init; } = int.MinValue;

    internal bool Wait { get; init; }

    internal DeferredEntity Kept { get; set; }

    internal void Arrive() {
      Interlocked.Increment(ref Started);
      if (!Wait) {
        return;
      }

      if (Interlocked.Increment(ref _inside) >= 2) {
        _met.Set();
      }

      if (!_met.Wait(TimeSpan.FromSeconds(30))) {
        Interlocked.Increment(ref MissedRendezvous);
      }
    }
  }

  /// <summary>Moves positions by velocities, and records a new entity for every third row.</summary>
  internal readonly struct Move(Probe probe) : ISystem, ISchedulable<Move> {
    private readonly Probe? _probe = probe;

    public static IScheduledSystem Schedule(World world, in Move system)
      => new Running(system._probe, world.Query().Write<Position>().Read<Velocity>().Prepare(),
        static (scope, commands) =>
        {
          foreach (var chunk in scope) {
            var positions = chunk.Write<Position>();
            var velocities = chunk.Read<Velocity>();
            for (var row = 0; row < positions.Length; row++) {
              positions[row].Value += velocities[row].Value;
              if (row % 3 == 0) {
                commands.Add(commands.Create(), new Health((int)positions[row].Value.X));
              }
            }
          }
        });

    public static void DeclareAccess(ScheduleAccess access)
      => access.Write<Position>().Read<Velocity>();
  }

  /// <summary>Heals every health, and records the destruction of the entities whose health was even.</summary>
  internal readonly struct Heal(Probe probe) : ISystem, ISchedulable<Heal> {
    private readonly Probe? _probe = probe;

    public static IScheduledSystem Schedule(World world, in Heal system) {
      var probe = system._probe;
      return new Running(probe, world.Query().Write<Health>().Prepare(), (scope, commands) =>
      {
        foreach (var chunk in scope) {
          var entities = chunk.Entities;
          var health = chunk.Write<Health>();
          for (var row = 0; row < health.Length; row++) {
            if (probe is not null &&
                health[row].Value == probe.Trip) {
              throw new InvalidOperationException("Tripped.");
            }

            if (health[row].Value % 2 == 0) {
              commands.Destroy(entities[row]);
            }

            health[row].Value++;
          }
        }
      });
    }

    public static void DeclareAccess(ScheduleAccess access)
      => access.Write<Health>();
  }

  /// <summary>
  ///   Counts what is constructed into a resource; it records nothing. Writing a resource takes a write scope,
  ///   though the query only reads.
  /// </summary>
  internal readonly struct Census(Probe probe) : ISystem, ISchedulable<Census> {
    private readonly Probe? _probe = probe;

    public static IScheduledSystem Schedule(World world, in Census system)
      => new Running(system._probe, world.Query().Read<Constructed>().Prepare(), static (scope, _) =>
      {
        ref var tally = ref scope.Resource<Tally>();
        foreach (var chunk in scope) {
          tally.Rows += chunk.Count;
          foreach (var constructed in chunk.Read<Constructed>()) tally.Sum += constructed.Value;
        }
      });

    public static void DeclareAccess(ScheduleAccess access)
      => access.Read<Constructed>().WriteResource<Tally>();
  }

  /// <summary>
  ///   Writes positions too, so it conflicts with <see cref="Move" />, and records a new velocity for the entities
  ///   <see cref="Heal" /> left alive: their health is even once healed.
  /// </summary>
  internal readonly struct Drift(Probe probe) : ISystem, ISchedulable<Drift> {
    private readonly Probe? _probe = probe;

    public static IScheduledSystem Schedule(World world, in Drift system)
      => new Running(system._probe, world.Query().Write<Position>().Read<Health>().Prepare(),
        static (scope, commands) =>
        {
          foreach (var chunk in scope) {
            var entities = chunk.Entities;
            var positions = chunk.Write<Position>();
            var health = chunk.Read<Health>();
            for (var row = 0; row < positions.Length; row++) {
              positions[row].Value *= 2;
              if (health[row].Value % 2 == 0) {
                commands.Set(entities[row], new Velocity(Vector3.UnitY));
              }
            }
          }
        });

    public static void DeclareAccess(ScheduleAccess access)
      => access.Write<Position>().Read<Health>();
  }

  /// <summary>Declares that it only reads velocities, but writes positions: the declaration lies.</summary>
  internal readonly struct Liar(Probe probe) : ISystem, ISchedulable<Liar> {
    private readonly Probe? _probe = probe;

    public static IScheduledSystem Schedule(World world, in Liar system)
      => new Running(system._probe, world.Query().Write<Position>().Prepare(), static (scope, _) =>
      {
        foreach (var chunk in scope) chunk.Write<Position>();
      });

    public static void DeclareAccess(ScheduleAccess access)
      => access.Read<Velocity>();
  }

  /// <summary>
  ///   Two systems that agree on when they hold their scopes, so a test does not depend on timing: the holder
  ///   acquires and waits, the taker acquires only once the holder holds, and lets the holder go either way.
  /// </summary>
  internal sealed class Handshake : IDisposable {
    private readonly static TimeSpan _limit = TimeSpan.FromSeconds(30);

    private ManualResetEventSlim Held { get; } = new();

    internal ManualResetEventSlim Release { get; } = new();

    public void Dispose() {
      Held.Dispose();
      Release.Dispose();
    }

    internal void Hold() {
      Held.Set();
      Release.Wait(_limit);
    }

    internal void AwaitHolder()
      => Held.Wait(_limit);
  }

  /// <summary>Declares that it only reads velocities, but holds positions for writing until it is let go.</summary>
  internal readonly struct Holder(Handshake handshake) : ISystem, ISchedulable<Holder> {
    private readonly Handshake? _handshake = handshake;

    public static IScheduledSystem Schedule(World world, in Holder system) {
      var handshake = system._handshake!;
      return new Running(null, world.Query().Write<Position>().Prepare(), (_, _) => handshake.Hold());
    }

    public static void DeclareAccess(ScheduleAccess access)
      => access.Read<Velocity>();
  }

  /// <summary>Declares positions honestly and takes them while the holder has them.</summary>
  internal readonly struct Taker(Handshake handshake) : ISystem, ISchedulable<Taker> {
    private readonly Handshake? _handshake = handshake;

    public static IScheduledSystem Schedule(World world, in Taker system)
      => new Taking(system._handshake!, world.Query().Write<Position>().Prepare());

    public static void DeclareAccess(ScheduleAccess access)
      => access.Write<Position>();
  }

  private sealed class Taking(Handshake handshake, PreparedQuery query) : IScheduledSystem {
    public void Run(CommandBuffer commands) {
      handshake.AwaitHolder();
      try {
        using var scope = query.Write();
      }
      finally {
        handshake.Release.Set();
      }
    }
  }

  /// <summary>Creates an entity, and keeps what stood for it, to use it again in the next run.</summary>
  internal readonly struct Keeper(Probe probe) : ISystem, ISchedulable<Keeper> {
    private readonly Probe? _probe = probe;

    public static IScheduledSystem Schedule(World world, in Keeper system)
      => new Keeping(system._probe!);

    public static void DeclareAccess(ScheduleAccess access)
      => access.Read<Constructed>();
  }

  /// <summary>What a system does with its scope. A named delegate, because on net8.0 Action cannot take a ref struct.</summary>
  private delegate void ScopeWork(QueryWriteScope scope, CommandBuffer commands);

  private sealed class Running(Probe? probe, PreparedQuery query, ScopeWork write)
    : IScheduledSystem {
    public void Run(CommandBuffer commands) {
      probe?.Arrive();
      using var scope = query.Write();
      write(scope, commands);
    }
  }

  private sealed class Keeping(Probe probe) : IScheduledSystem {
    public void Run(CommandBuffer commands) {
      probe.Arrive();
      if (probe.Kept != default) {
        commands.Add(probe.Kept, new Health(1));
      }

      probe.Kept = commands.Create();
    }
  }
}

// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.Tests.Schedules;

/// <summary>
///   Systems that implement the scheduling contract by hand, so the schedule is tested without the generator.
/// </summary>
internal static class HandwrittenSystems {
  /// <summary>Runs an arbitrary body with the World and the buffer of its group.</summary>
  internal readonly struct Step(Action<World, CommandBuffer> body) : ISchedulable<Step> {
    private readonly Action<World, CommandBuffer>? _body = body;

    public static IScheduledSystem Schedule(World world, in Step system)
      => new Scheduled(world,
        system._body ?? throw new InvalidOperationException("A default Step has no body to run."));

    private sealed class Scheduled(World world, Action<World, CommandBuffer> body) : IScheduledSystem {
      public void Run(CommandBuffer commands)
        => body(world, commands);
    }
  }

  /// <summary>
  ///   Adds its amount plus one to every Health through a query prepared when it is scheduled. The default value
  ///   therefore adds one, which makes both ways of adding a system observable.
  /// </summary>
  internal readonly struct Heal(int amount) : ISchedulable<Heal> {
    private readonly int _amount = amount;

    public static IScheduledSystem Schedule(World world, in Heal system)
      => new Scheduled(world.Query().Write<Health>().Prepare(), system._amount + 1);

    private sealed class Scheduled(PreparedQuery query, int amount) : IScheduledSystem {
      public void Run(CommandBuffer commands) {
        using var scope = query.Write();
        foreach (var chunk in scope) {
          foreach (ref var health in chunk.Write<Health>()) health.Value += amount;
        }
      }
    }
  }

  /// <summary>Fails while it is being prepared, like a system whose component is not registered.</summary>
  internal readonly struct Unpreparable : ISchedulable<Unpreparable> {
    public static IScheduledSystem Schedule(World world, in Unpreparable system)
      => throw new InvalidOperationException("This system cannot be prepared.");
  }
}

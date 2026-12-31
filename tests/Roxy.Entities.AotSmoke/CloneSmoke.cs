// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using static Roxy.Entities.AotSmoke.SmokeComponents;

namespace Roxy.Entities.AotSmoke;

/// <summary>
///   Exercises cloning as a consumer: a tank whose mounts are found through the generated mapper of a link, copied many
///   times on the World and once by each call of a parallel system.
/// </summary>
internal static partial class CloneSmoke {
  private const int COPIES = 2000;
  private const int MOUNTS = 3;
  private const int WORKERS = 2;

  internal static void Run() {
    using var pool = new WorkerPool(WORKERS);
    var runtime = new RuntimeBuilder().AddModule<SmokeModule>().UseWorkers(pool).Build();
    using var world = runtime.CreateWorld();
    var outside = world.Create();
    var tank = CreateTank(world, outside);

    using (var copies = world.CloneMany(tank, COPIES)) {
      var index = 0;
      foreach (var chunk in copies) {
        foreach (ref var health in chunk.Write<Health>()) health = new Health(++index);
      }

      Check(index == COPIES, "The scope does not show every copy.");
    }

    Verify(world, tank, outside, COPIES);

    for (var index = 0; index < COPIES; index++) world.Add(world.Create(), new CloneOrder(tank, COPIES + 1 + index));
    using var schedule = world.Schedule().Group("Clone", static group => group.Add<CloneTanks>()).Build();
    schedule.Run();
    Verify(world, tank, outside, 2 * COPIES);

    using var commands = world.CreateCommandBuffer();
    commands.Destroy(tank);
    commands.Clone(tank);
    Check(commands.Playback() is { Succeeded: false, Error: PlaybackError.EntityNotAlive },
      "A destroyed entity was cloned.");
  }

  private static Entity CreateTank(World world, Entity outside) {
    var tank = world.Create();
    world.Add(tank, new Health(0));
    world.Add(tank, new Link(outside));
    world.Add(tank, new CleanupSmoke.Socket(1));
    var mounts = new Mount[MOUNTS];
    for (var index = 0; index < MOUNTS; index++) {
      var mount = world.Create();
      world.Add(mount, new Link(tank));
      world.Add(mount, new Shield(index));
      mounts[index] = new Mount(mount);
    }

    using (var write = world.Write()) {
      write.SetEnabled<Shield>(mounts[1].Value, false);
    }

    world.AddBuffer(tank, new ReadOnlySpan<Mount>(mounts));
    return tank;
  }

  private static void Verify(World world, Entity source, Entity outside, int copies) {
    Check(world.EntityCount == 2 + MOUNTS + copies * (1 + MOUNTS), "The wrong number of entities was cloned.");
    var seen = new HashSet<Entity>();
    var values = new HashSet<int>();
    var tanks = world.Query().Read<Health>().Read<Link>().Read<Mount>().Prepare();
    using var read = world.Read();
    using var scope = tanks.Read();
    foreach (var chunk in scope) {
      var mounts = chunk.ReadBuffers<Mount>();
      for (var row = 0; row < chunk.Count; row++) {
        var tank = chunk.Entities[row];
        Check(values.Add(chunk.Read<Health>()[row].Value), "Two copies have the same value.");
        Check(chunk.Read<Link>()[row].Target == outside, "A reference to an entity outside the group changed.");
        Check(read.Has<CleanupSmoke.Socket>(tank) == (tank == source), "A cleanup component was copied.");
        Check(mounts[row].Length == MOUNTS, "A copy lost a mount.");
        for (var index = 0; index < MOUNTS; index++) {
          var mount = mounts[row][index].Value;
          Check(seen.Add(mount), "Two copies share a mount.");
          Check(read.Get<Link>(mount).Target == tank, "A mount does not name its own tank.");
          Check(read.IsEnabled<Shield>(mount) == (index != 1), "An enabled state was not copied.");
        }
      }
    }

    Check(values.Count == copies + 1 && values.Max() == copies, "A copy is missing.");
  }

  private static void Check(bool condition, string message) {
    if (!condition) {
      throw new InvalidOperationException(message);
    }
  }

  /// <summary>Something that belongs to a tank. Two of the three are outside the chunk.</summary>
  [BufferElement(InlineCapacity = 1)]
  internal readonly record struct Mount(Entity Value) : IBufferElement, ILinkComponent;

  [Component]
  [StructLayout(LayoutKind.Sequential)]
  internal readonly record struct CloneOrder(Entity Source, int Health) : IComponent;

  /// <summary>Turns each order into a copy of its source.</summary>
  [System]
  [Parallel]
  [SuppressMessage("ReSharper", "MemberCanBePrivate.Global",
    Justification = "Execute is the kernel contract a consumer declares; it stays public as in the documented form.")]
  internal readonly partial struct CloneTanks : ISystem {
    public void Execute(Entity order, in CloneOrder cloneOrder, CommandBuffer commands) {
      commands.Destroy(order);
      commands.Set(commands.Clone(cloneOrder.Source), new Health(cloneOrder.Health));
    }
  }
}

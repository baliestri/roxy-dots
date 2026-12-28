// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using Roxy.Entities.Serialization;
using static Roxy.Entities.AotSmoke.SmokeComponents;

namespace Roxy.Entities.AotSmoke;

/// <summary>
///   Exercises cleanup components as a consumer: systems that create and release something outside the World, a buffer
///   that waits with the entity, and a snapshot taken while entities wait.
/// </summary>
internal static partial class CleanupSmoke {
  private const int ENTITIES = 3000;

  internal static void Run() {
    var runtime = new RuntimeBuilder().AddModule<SmokeModule>().Build();
    var sockets = new Sockets();
    using var world = runtime.CreateWorld();
    var entities = new Entity[ENTITIES];
    for (var index = 0; index < ENTITIES; index++) {
      entities[index] = world.Create();
      world.Add(entities[index], new Health(index));
    }

    using var schedule = world.Schedule()
      .Group("Open", group => group.Add(new OpenSystem(sockets)))
      .Group("Close", group => group.Add(new CloseSystem(sockets)))
      .Build();
    schedule.Run();
    Check(sockets.Open == ENTITIES, "Every entity must have opened a socket.");

    for (var index = 0; index < ENTITIES; index += 2) world.Destroy(entities[index]);
    VerifyWaiting(world, entities);
    VerifySnapshot(runtime, world, sockets.Open);

    schedule.Run();
    Check(sockets.Open == ENTITIES / 2, "Only the sockets of destroyed entities must close.");
    Check(world.GetStatistics() is { EntityCount: ENTITIES / 2, AwaitingCleanupCount: 0 },
      "An entity with nothing left to clean up was kept.");
    VerifyBuffer(world, entities[1]);
  }

  private static void VerifyWaiting(World world, Entity[] entities) {
    Check(!world.Exists(entities[0]) && world.IsAwaitingCleanup(entities[0]), "A destroyed entity must wait.");
    Check(world.Exists(entities[1]) && !world.IsAwaitingCleanup(entities[1]), "A living entity must not wait.");
    Check(world.GetStatistics() is { EntityCount: ENTITIES / 2, AwaitingCleanupCount: ENTITIES / 2 },
      "Living and destroyed entities are not counted apart.");
    using var read = world.Read();
    Check(read.Has<Socket>(entities[0]) && !read.Has<Health>(entities[0]), "The wrong components were kept.");
  }

  private static void VerifySnapshot(Runtime runtime, World source, int open) {
    var writer = new ArrayBufferWriter<byte>();
    WorldSnapshot.Write(source, writer);
    using var target = runtime.CreateWorld();
    WorldSnapshot.Read(target, writer.WrittenSpan);

    Check(target.GetStatistics() is { EntityCount: ENTITIES / 2, AwaitingCleanupCount: ENTITIES / 2 },
      "A snapshot lost entities that wait.");
    var sockets = 0;
    using (var scope = target.Query().Read<Socket>().Prepare().Read()) {
      foreach (var chunk in scope) sockets += chunk.Count;
    }

    Check(sockets == open, "A snapshot lost what is to be cleaned up.");
  }

  private static void VerifyBuffer(World world, Entity entity) {
    world.AddBuffer(entity, [new Lease(1), new Lease(2), new Lease(3)]);
    using var commands = world.CreateCommandBuffer();
    commands.Destroy(entity);
    commands.Remove<Socket>(entity);
    Check(commands.Playback().Succeeded && world.IsAwaitingCleanup(entity), "The buffer must keep the entity.");

    using (var read = world.Read()) {
      Check(read.GetBuffer<Lease>(entity).AsReadOnlySpan() is [{ Id: 1 }, { Id: 2 }, { Id: 3 }],
        "A buffer changed when its entity was destroyed.");
    }

    Check(world.GetStatistics().BufferBlockCount == 1, "The block of the buffer must have moved with it.");
    commands.Reset();
    commands.Remove<Lease>(entity);
    Check(commands.Playback().Succeeded && !world.IsAwaitingCleanup(entity), "The entity must be gone.");
    Check(world.GetStatistics().BufferBlockCount == 0, "The block of the buffer was not freed.");
  }

  private static void Check(bool condition, string message) {
    if (!condition) {
      throw new InvalidOperationException(message);
    }
  }

  /// <summary>A handle that has to be given back.</summary>
  [Component]
  internal readonly record struct Socket(int Handle) : ICleanupComponent;

  /// <summary>One of several things to give back, of which one fits in the chunk.</summary>
  [BufferElement(InlineCapacity = 1)]
  internal readonly record struct Lease(int Id) : IBufferElement, ICleanupComponent;

  /// <summary>Gives a socket to every living entity with health.</summary>
  [System]
  [WithAll<Health>]
  [WithNone<Socket>]
  [SuppressMessage("ReSharper", "MemberCanBePrivate.Global",
    Justification = "Execute is the kernel contract a consumer declares; it stays public as in the documented form.")]
  internal readonly partial struct OpenSystem(Sockets sockets) : ISystem {
    public void Execute(Entity entity, CommandBuffer commands)
      => commands.Add(entity, new Socket(sockets.Create()));
  }

  /// <summary>Closes the socket of every destroyed entity.</summary>
  [System]
  [WithAll<AwaitingCleanup>]
  [SuppressMessage("ReSharper", "MemberCanBePrivate.Global",
    Justification = "Execute is the kernel contract a consumer declares; it stays public as in the documented form.")]
  internal readonly partial struct CloseSystem(Sockets sockets) : ISystem {
    public void Execute(Entity entity, in Socket socket, CommandBuffer commands) {
      sockets.Close(socket.Handle);
      commands.Remove<Socket>(entity);
    }
  }

  internal sealed class Sockets {
    private readonly HashSet<int> _open = [];
    private int _last;

    internal int Open => _open.Count;

    internal int Create() {
      _open.Add(++_last);
      return _last;
    }

    internal void Close(int handle)
      => Check(_open.Remove(handle), "A socket was closed twice.");
  }
}

// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using Roxy.Entities.Serialization;
using static Roxy.Entities.AotSmoke.SmokeComponents;

namespace Roxy.Entities.AotSmoke;

/// <summary>
///   Exercises buffers as a consumer: elements in the chunk and outside it, through scopes, chunks, lookups, and
///   parallel traversals, generated systems, commands, blueprints, and snapshots, and the memory they leave behind.
/// </summary>
internal static partial class BufferSmoke {
  // Enough chunks for a parallel traversal to wake a worker.
  private const int ENTITIES = 8000;
  private const int WORKERS = 2;

  internal static void Run() {
    using var pool = new WorkerPool(WORKERS);
    using var world = new RuntimeBuilder().AddModule<SmokeModule>().UseWorkers(pool).Build().CreateWorld();
    var entities = new Entity[ENTITIES];
    for (var index = 0; index < ENTITIES; index++) {
      entities[index] = world.Create();
      world.AddBuffer(entities[index], [new Stop(index)]);
    }

    Check(world.GetStatistics().BufferBlockCount == 0, "One stop fits in the chunk.");
    VerifyScopes(world, entities[0]);
    VerifyTraversal(world, entities);
    VerifyLookup(world, entities);
    VerifySystems(world, entities);
    VerifyRelease(world, entities);
    VerifyCommands();
    VerifyBlueprint();
    VerifySnapshot();
  }

  private static void VerifyScopes(World world, Entity entity) {
    using (var write = world.Write()) {
      var stops = write.GetBuffer<Stop>(entity);
      stops.AddRange([new Stop(1), new Stop(2), new Stop(3)]);
      stops.RemoveAt(0);
      stops.RemoveAtSwapBack(0);
      stops[0] = new Stop(7);
      Check(stops.Length == 2 && stops.Capacity >= 4, "A buffer did not grow.");
      stops.TrimExcess();
      Check(stops.Capacity == 2, "A buffer did not go back to the chunk.");
      stops.Resize(1);
      stops[0] = new Stop(0);
    }

    Check(world.GetStatistics().BufferBlockCount == 0, "A buffer kept memory it does not use.");
  }

  private static void VerifyTraversal(World world, Entity[] entities) {
    var query = world.Query().Write<Stop>().Prepare();
    using (var scope = query.Write()) {
      scope.ForEachParallel(new Extend(query.Buffers<Stop>()));
    }

    Check(world.GetStatistics().BufferBlockCount == ENTITIES, "Every buffer must have grown.");
    using var read = world.Read();
    for (var index = 0; index < ENTITIES; index++) {
      var stops = read.GetBuffer<Stop>(entities[index]);
      Check(stops.Length == 5, "A buffer has the wrong length.");
      for (var stop = 0; stop < stops.Length; stop++)
        Check(stops[stop].Value == index + stop, "A buffer has the wrong elements.");
    }
  }

  private static void VerifyLookup(World world, Entity[] entities) {
    var walker = world.Create();
    world.Add(walker, new Link(entities[3]));
    var found = 0;
    using (var scope = world.Query().Read<Link>().ReadLookup<Stop>().Prepare().Read()) {
      foreach (var chunk in scope) {
        var links = chunk.Read<Link>();
        var stops = chunk.ReadBufferLookup<Stop>();
        Check(!stops.Has(walker), "An entity without a buffer was found.");
        foreach (ref readonly var link in links)
          if (stops.TryFind(link.Target, out var buffer)) {
            found += buffer[^1].Value;
          }
      }
    }

    Check(found == 7, "A lookup reached the wrong buffer.");
    world.Destroy(walker);
  }

  // Every buffer has five stops here, from its index on.
  private static void VerifySystems(World world, Entity[] entities) {
    ExtendSystem.Prepare(world).Run(default);
    var walker = world.Create();
    world.Add(walker, new Health(0));
    world.AddBuffer(walker, [new Contact(entities[3]), new Contact(walker), new Contact(entities[4])]);
    VisitSystem.Prepare(world).Run(default);

    using (var read = world.Read()) {
      for (var index = 0; index < ENTITIES; index++) {
        var stops = read.GetBuffer<Stop>(entities[index]);
        Check(stops.Length == 6 && stops[^1].Value == index + 5, "A system did not extend a buffer.");
      }

      Check(read.Get<Health>(walker).Value == 8 + 9, "A system reached the wrong buffers.");
    }

    world.Destroy(walker);
  }

  private static void VerifyRelease(World world, Entity[] entities) {
    for (var index = 0; index < ENTITIES; index++)
      if (index % 2 == 0) {
        world.Destroy(entities[index]);
      }
      else {
        world.Add(entities[index], new Health(index));
        world.Remove<Stop>(entities[index]);
      }

    var statistics = world.GetStatistics();
    Check(statistics is { BufferBlockCount: 0, BufferBytes: 0, EntityCount: ENTITIES / 2 },
      "Buffers were not freed with their entities.");
  }

  private static void VerifyCommands() {
    using var world = new RuntimeBuilder().AddModule<SmokeModule>().Build().CreateWorld();
    using var commands = world.CreateCommandBuffer();
    var first = commands.Create();
    commands.AddBuffer(first, [new Stop(1), new Stop(2), new Stop(3)]);
    commands.AppendToBuffer(first, new Stop(4));
    var second = commands.Create();
    commands.AddBuffer(second, [new Stop(5)]);
    Check(commands.Playback().Succeeded, "Commands on created entities failed.");
    var (one, other) = (commands.Resolve(first), commands.Resolve(second));

    commands.Reset();
    commands.SetBuffer(one, [new Stop(6)]);
    commands.AppendToBuffer(other, [new Stop(7), new Stop(8)]);
    Check(commands.Playback().Succeeded, "Commands on entities failed.");

    using var read = world.Read();
    Check(read.GetBuffer<Stop>(one).AsReadOnlySpan() is [{ Value: 6 }], "SetBuffer left other elements.");
    Check(read.GetBuffer<Stop>(other).AsReadOnlySpan() is [{ Value: 5 }, { Value: 7 }, { Value: 8 }],
      "AppendToBuffer left other elements.");
  }

  private static void VerifyBlueprint() {
    using var world = new RuntimeBuilder().AddModule<SmokeModule>().Build().CreateWorld();
    var blueprint = world.Blueprint().AddBuffer([new Stop(1), new Stop(2), new Stop(3)]).Add<Contact>().Prepare();
    blueprint.Create();
    using (var created = blueprint.CreateMany(ENTITIES)) {
      foreach (var chunk in created) {
        var stops = chunk.WriteBuffers<Stop>();
        var contacts = chunk.WriteBuffers<Contact>();
        for (var row = 0; row < stops.Count; row++) {
          Check(stops[row].AsSpan() is [{ Value: 1 }, { Value: 2 }, { Value: 3 }],
            "A blueprint gave other elements.");
          contacts[row].Add(new Contact(chunk.Entities[row]));
        }
      }
    }

    Check(world.GetStatistics().BufferBlockCount == ENTITIES + 1, "Every entity must have its own elements.");
  }

  private static void VerifySnapshot() {
    var runtime = new RuntimeBuilder().AddModule<SmokeModule>().Build();
    using var source = runtime.CreateWorld();
    var known = source.Create();
    source.Add(known, new Health(9));
    var holder = source.Create();
    source.AddBuffer(holder, [new Contact(known), new Contact(holder), new Contact(known)]);
    source.AddBuffer(holder, [new Stop(4)]);
    var writer = new ArrayBufferWriter<byte>();
    WorldSnapshot.Write(source, writer);

    using var target = runtime.CreateWorld();
    WorldSnapshot.Read(target, writer.WrittenSpan);

    var found = 0;
    using (var scope = target.Query().Read<Contact>().Read<Stop>().ReadLookup<Health>().Prepare().Read()) {
      foreach (var chunk in scope) {
        var contacts = chunk.ReadBuffers<Contact>()[0];
        Check(contacts.Length == 3 && contacts[1].Target == chunk.Entities[0], "A handle names another entity.");
        Check(chunk.ReadBuffers<Stop>()[0][0].Value == 4, "A restored buffer has other elements.");
        foreach (var contact in contacts.AsReadOnlySpan())
          if (chunk.ReadLookup<Health>().Find(contact.Target) is { HasValue: true } health) {
            found += health.Value.Value;
          }
      }
    }

    Check(found == 18, "The handles of a restored buffer do not name the target.");
  }

  private static void Check(bool condition, string message) {
    if (!condition) {
      throw new InvalidOperationException(message);
    }
  }

  private sealed class Extend(QueryBuffers<Stop> handle) : IWriteChunkWork {
    public void Execute(QueryWriteChunk chunk) {
      var buffers = chunk.WriteBuffers(handle);
      for (var row = 0; row < buffers.Count; row++) {
        var stops = buffers[row];
        for (var step = 0; step < 4; step++) stops.Add(new Stop(stops[^1].Value + 1));
      }
    }
  }

  /// <summary>Adds the stop that follows the last one, on several threads.</summary>
  [System]
  [Parallel]
  [SuppressMessage("ReSharper", "MemberCanBePrivate.Global",
    Justification = "Execute is the kernel contract a consumer declares; it stays public as in the documented form.")]
  internal readonly partial struct ExtendSystem : ISystem {
    public void Execute(WriteBuffer<Stop> stops)
      => stops.Add(new Stop(stops[^1].Value + 1));
  }

  /// <summary>Adds up the last stop of every contact that has one.</summary>
  [System]
  [SuppressMessage("ReSharper", "MemberCanBePrivate.Global",
    Justification = "Execute is the kernel contract a consumer declares; it stays public as in the documented form.")]
  internal readonly partial struct VisitSystem : ISystem {
    public void Execute(ReadBuffer<Contact> contacts, ref Health total, ReadBufferLookup<Stop> stops) {
      foreach (var contact in contacts.AsReadOnlySpan())
        if (stops.TryFind(contact.Target, out var found)) {
          total.Value += found[^1].Value;
        }
    }
  }
}

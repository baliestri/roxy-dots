// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Runtime.CompilerServices;
using static Roxy.Entities.AotSmoke.SmokeComponents;

namespace Roxy.Entities.AotSmoke;

/// <summary>Exercises prepared queries and command buffers through the public API only.</summary>
internal static class QueryCommandSmoke {
  private const int MOVERS = 1025;

  internal static void Run() {
    var runtime = new RuntimeBuilder()
      .RegisterComponent<Position>("Position")
      .RegisterComponent<Velocity>("Velocity")
      .RegisterComponent<Health>("Health")
      .RegisterTag<Player>("Player")
      .Build();
    using (var world = runtime.CreateWorld()) {
      var movers = RunQueries(world);
      RunCommands(world, movers);
    }

    VerifyBufferOutlivesWorld(runtime);
  }

  private static Entity[] RunQueries(World world) {
    // Prepared before any archetype exists; archetypes created later must be bound incrementally.
    var movement = world.Query().Write<Position>().Read<Velocity>().Prepare();
    var nonPlayers = world.Query().Read<Position>().None<Player>().Prepare();
    var moving = world.Query().Any<Velocity>().Any<Health>().Prepare();
    var movers = new Entity[MOVERS];
    for (var index = 0; index < movers.Length; index++) {
      movers[index] = world.Create();
      world.Add(movers[index], new Position(new Vector3(index, 0, 0)));
      world.Add(movers[index], new Velocity(Vector3.UnitX));
    }

    var empty = world.Create();
    var player = world.Create();
    world.Add(player, new Position(Vector3.Zero));
    world.Add<Player>(player);
    var wounded = world.Create();
    world.Add(wounded, new Health(3));
    var late = world.Query().Read<Position>().Read<Velocity>().Prepare();
    var everything = world.Query().Prepare();

    Check(Advance(movement) >= 3, "1025 movers must span several chunks.");
    VerifyMovers(world, movers, 1);
    Check(SetEquals(CollectRead(nonPlayers), movers), "None<Player> selected the wrong entities.");
    Check(SetEquals(CollectRead(moving), [.. movers, wounded]), "The Any group selected the wrong entities.");
    Check(SetEquals(CollectRead(late), movers), "A late query missed existing archetypes.");
    Check(SetEquals(CollectRead(everything), [.. movers, empty, player, wounded]),
      "An empty query must select every entity, including the empty one.");

    // Migration moves the player into new archetypes; every prepared query sees it without being rebuilt.
    world.Add(player, new Velocity(Vector3.UnitY));
    world.Remove<Player>(player);
    Check(SetEquals(CollectWrite(movement), [.. movers, player]) && SetEquals(CollectRead(late), [.. movers, player]),
      "Migration was not reflected by prepared queries.");
    Check(SetEquals(CollectRead(nonPlayers), [.. movers, player]), "Removing a tag must include the entity.");
    world.Destroy(player);
    world.Destroy(empty);
    world.Destroy(wounded);
    return movers;
  }

  [SuppressMessage("ReSharper", "AccessToDisposedClosure",
    Justification = "Expect invokes the delegate synchronously, before the buffer's using scope ends.")]
  private static void RunCommands(World world, Entity[] movers) {
    var movement = world.Query().Write<Position>().Read<Velocity>().Prepare();
    using var commands = world.CreateCommandBuffer(MOVERS, MOVERS * Unsafe.SizeOf<Health>());
    using (var scope = movement.Write()) {
      foreach (var chunk in scope) {
        var entities = chunk.Entities;
        var positions = chunk.Write<Position>();
        for (var row = 0; row < positions.Length; row++) {
          positions[row].Value += Vector3.One;
          commands.Add(entities[row], new Health(17));
        }
      }

      // Recording is allowed under the scope, but playback needs exclusive structural access.
      Expect<InvalidOperationException>(() => commands.Playback());
      Check(commands is { State: CommandBufferState.Recording, LastResult: null },
        "A rejected playback must keep the buffer recordable.");
    }

    var result = commands.Playback();
    Check(result is { Succeeded: true, AppliedCount: MOVERS }, "All recorded health components must be added.");
    VerifyHealth(world, movers, 17);
    commands.Reset();
    RunSequences(world, commands, movers[0]);
    RunFailurePrefix(world, commands, movers[1]);
    ReleaseEverything(world, commands, movers);
  }

  private static void RunSequences(World world, CommandBuffer commands, Entity entity) {
    var value = new Health(40);
    commands.Remove<Health>(entity);
    commands.Add(entity, in value);
    value.Value = 99;
    commands.Set(entity, new Health(41));
    commands.Add<Player>(entity);
    commands.Remove<Player>(entity);
    commands.Add<Player>(entity);
    Check(commands.Playback() is { Succeeded: true, AppliedCount: 6 }, "Add/Set/Remove sequence failed.");
    using (var read = world.Read()) {
      Check(read.Get<Health>(entity).Value == 41 && read.Has<Player>(entity),
        "Recorded payloads were not copied or applied in order.");
    }

    Expect<InvalidOperationException>(() => commands.Playback());
    commands.Reset();
  }

  private static void RunFailurePrefix(World world, CommandBuffer commands, Entity entity) {
    commands.Set(entity, new Health(5));
    commands.Add<Health>(entity);
    commands.Set(entity, new Health(9));
    var result = commands.Playback();
    Check(result == new PlaybackResult(1, 1, PlaybackError.ComponentAlreadyPresent) &&
          result.Category == PlaybackErrorCategory.Semantic && commands.State == CommandBufferState.Faulted,
      "A semantic failure must report the failing index and keep the prefix.");
    using (var read = world.Read()) {
      Check(read.Get<Health>(entity).Value == 5, "The suffix after a failure must not run.");
    }

    Expect<InvalidOperationException>(() => commands.Playback());
    Expect<InvalidOperationException>(() => commands.Destroy(entity));
    commands.Reset();
    Check(commands is { State: CommandBufferState.Recording, LastResult: null },
      "Reset must return to Recording and clear the last result.");
  }

  private static void ReleaseEverything(World world, CommandBuffer commands, Entity[] movers) {
    foreach (var entity in movers) commands.Destroy(entity);
    Check(commands.Playback() is { Succeeded: true, AppliedCount: MOVERS }, "Destroy playback failed.");
    var statistics = world.GetStatistics();
    var buffer = commands.GetStatistics();
    Check(world.EntityCount == 0 && statistics is { ChunkCount: 0, ActivePayloadBytes: 0 },
      "Destroy playback did not return native payloads.");
    Check(statistics.CommandsRecorded == buffer.TotalRecorded && statistics.CommandsExecuted == buffer.TotalApplied &&
          buffer.TotalApplied == buffer.TotalRecorded - 2,
      "Counters must separate recorded commands from the applied prefix.");
  }

  [SuppressMessage("ReSharper", "AccessToDisposedClosure",
    Justification = "Expect invokes the delegate synchronously, before the buffer is disposed in finally.")]
  private static void VerifyBufferOutlivesWorld(Runtime runtime) {
    var world = runtime.CreateWorld();
    var commands = world.CreateCommandBuffer();
    try {
      commands.Add<Player>(world.Create());
      world.Dispose();
      Expect<ObjectDisposedException>(() => commands.Playback());
      commands.Reset();
    }
    finally {
      commands.Dispose();
      world.Dispose();
    }

    Check(commands.State == CommandBufferState.Disposed, "A buffer must be disposable after its World.");
  }

  private static int Advance(PreparedQuery movement) {
    var chunks = 0;
    using var scope = movement.Write();
    foreach (var chunk in scope) {
      var positions = chunk.Write<Position>();
      var velocities = chunk.Read<Velocity>();
      for (var row = 0; row < positions.Length; row++) positions[row].Value += velocities[row].Value;
      chunks++;
    }

    return chunks;
  }

  private static void VerifyMovers(World world, Entity[] movers, float offset) {
    using var read = world.Read();
    for (var index = 0; index < movers.Length; index++)
      Check(read.Get<Position>(movers[index]).Value == new Vector3(index + offset, 0, 0),
        "Chunk traversal did not update every entity exactly once.");
  }

  private static void VerifyHealth(World world, Entity[] movers, int expected) {
    using var read = world.Read();
    foreach (var entity in movers)
      Check(read.Get<Health>(entity).Value == expected, "Recorded Add was not applied to every entity.");
  }

  private static HashSet<Entity> CollectRead(PreparedQuery query) {
    var result = new HashSet<Entity>();
    using var scope = query.Read();
    foreach (var chunk in scope) {
      foreach (var entity in chunk.Entities) Check(result.Add(entity), "A query returned an entity twice.");
    }

    return result;
  }

  private static HashSet<Entity> CollectWrite(PreparedQuery query) {
    var result = new HashSet<Entity>();
    using var scope = query.Write();
    foreach (var chunk in scope) {
      foreach (var entity in chunk.Entities) Check(result.Add(entity), "A query returned an entity twice.");
    }

    return result;
  }

  private static bool SetEquals(HashSet<Entity> actual, Entity[] expected)
    => actual.SetEquals(expected) && actual.Count == expected.Length;

  private static void Check(bool condition, string message) {
    if (!condition) {
      throw new InvalidOperationException(message);
    }
  }

  private static void Expect<TException>(Action action) where TException : Exception {
    try {
      action();
    }
    catch (TException exception) when (exception.GetType() == typeof(TException)) {
      return;
    }

    throw new InvalidOperationException($"Expected {typeof(TException).Name} was not thrown.");
  }
}

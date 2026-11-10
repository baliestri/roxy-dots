// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under zlib license.
// See the LICENSE file in the repository root for full license text.

using System.Numerics;
using System.Runtime.CompilerServices;

namespace Roxy.Entities.AotSmoke;

internal static class StorageSmoke {
  internal static void Run() {
    var runtime = new RuntimeBuilder()
      .RegisterComponent<SmokeComponents.Position>("Position")
      .RegisterComponent<SmokeComponents.Value<int>>("Value<int>")
      .RegisterComponent<SmokeComponents.Constructed>("Constructed")
      .RegisterTag<SmokeComponents.Player>("Player")
      .Build();

    Check(runtime.Components.Count == 4 &&
          runtime.Components.Contains<SmokeComponents.Position>() &&
          runtime.Components.Contains<SmokeComponents.Value<int>>() &&
          runtime.Components.Contains<SmokeComponents.Constructed>() &&
          runtime.Components.Contains<SmokeComponents.Player>() &&
          !runtime.Components.Contains<SmokeComponents.Value<long>>(), "Typed component registration failed.");

    Check(Unsafe.SizeOf<SmokeComponents.Position>() == 12 &&
          Unsafe.SizeOf<SmokeComponents.Value<int>>() == 4, "Concrete component sizes are incorrect.");

    RunWorldLifecycle(runtime);
  }

  private static void RunWorldLifecycle(Runtime runtime) {
    using var first = runtime.CreateWorld();
    using var second = runtime.CreateWorld();
    Check(first.Id != 0 && second.Id != 0 && first.Id != second.Id && first.EntityCount == 0 &&
          first.GetStatistics() == new WorldStatistics(0, 0, 0, 1, 0, 0, 0, 0, 0),
      "World identity or initial storage is incorrect.");

    VerifyAccessLifetimes(first, second);
    RunEntityLifecycle(first, second);
    RunTypedStorage(first);
    VerifyDisposal(first);
  }

  private static void VerifyAccessLifetimes(World first, World second) {
    using var reader = first.Read();
    using var anotherReader = first.Read();
    using var writer = second.Write();
    ExpectInvalidOperation(() => first.Dispose());
    ExpectInvalidOperation(() =>
    {
      using var blocked = first.Write();
    });
    ExpectInvalidOperation(() => first.Create());
    ExpectInvalidOperation(() => second.Dispose());
    ExpectInvalidOperation(() =>
    {
      using var blocked = second.Read();
    });
    ExpectInvalidOperation(() =>
    {
      using var blocked = second.Write();
    });
    Check(first.EntityCount == 0 && second.EntityCount == 0,
      "Rejected access or disposal changed World storage.");
    reader.Dispose();
    reader.Dispose();
    ExpectInvalidOperation(first.Dispose);
    anotherReader.Dispose();
    using (var exclusive = first.Write()) { }

    writer.Dispose();
    writer.Dispose();
    using var available = second.Read();
  }

  private static void VerifyDisposal(World first) {
    var id = first.Id;
    var entity = first.Create();
    first.Add<SmokeComponents.Position>(entity);
    Check(first.GetStatistics().ActivePayloadBytes == 16384,
      "World disposal scenario must own a live native payload.");
    first.Dispose();
    first.Dispose();
    var rejected = false;
    try {
      first.Read();
    }
    catch (ObjectDisposedException) {
      rejected = true;
    }

    Check(rejected && first.Id == id, "Disposed World access was not rejected or identity changed.");
  }

  private static void RunTypedStorage(World world) {
    var entity = world.Create();
    var position = new SmokeComponents.Position(new Vector3(1, 2, 3));
    var value = new SmokeComponents.Value<int>(17);
    world.Add(entity, in position);
    world.Add(entity, in value);
    world.Add<SmokeComponents.Player>(entity);
    world.Add<SmokeComponents.Constructed>(entity);
    using (var read = world.Read()) {
      Check(read.Get<SmokeComponents.Position>(entity).Value == position.Value &&
            read.Get<SmokeComponents.Value<int>>(entity).Data == 17 &&
            read.Has<SmokeComponents.Player>(entity) &&
            read.Get<SmokeComponents.Constructed>(entity).Value == 0 &&
            new SmokeComponents.Constructed().Value == 42,
        "Migration did not preserve typed data or zero initialization.");
    }

    WriteTypedStorage(world, entity);
    world.Remove<SmokeComponents.Value<int>>(entity);
    VerifyTypedRemoval(world, entity);
    world.Remove<SmokeComponents.Player>(entity);
    using (var read = world.Read()) {
      Check(!read.Has<SmokeComponents.Player>(entity) &&
            read.Get<SmokeComponents.Position>(entity).Value == new Vector3(4, 5, 6),
        "Tag removal corrupted typed data.");
    }

    world.Remove<SmokeComponents.Constructed>(entity);
    world.Remove<SmokeComponents.Position>(entity);
    world.Destroy(entity);
    Check(world.EntityCount == 0 && world.GetStatistics().ActivePayloadBytes == 0,
      "Typed storage did not release native payloads.");
  }

  private static void WriteTypedStorage(World world, Entity entity) {
    using var write = world.Write();
    ref var borrowed = ref write.Get<SmokeComponents.Position>(entity);
    borrowed.Value = new Vector3(4, 5, 6);
    write.Set(entity, new SmokeComponents.Value<int>(99));
    write.Set(entity, in write.Get<SmokeComponents.Value<int>>(entity));
    Check(write.Has<SmokeComponents.Player>(entity) &&
          write.Get<SmokeComponents.Value<int>>(entity).Data == 99, "Scoped generic component writes failed.");
  }

  private static void VerifyTypedRemoval(World world, Entity entity) {
    using var read = world.Read();
    Check(world.Exists(entity) && world.EntityCount == 1 &&
          !read.Has<SmokeComponents.Value<int>>(entity) && read.Has<SmokeComponents.Player>(entity) &&
          read.Get<SmokeComponents.Constructed>(entity).Value == 0 &&
          read.Get<SmokeComponents.Position>(entity).Value == new Vector3(4, 5, 6) &&
          world.GetStatistics().ChunkCount == 1,
      "Component removal corrupted identity, values or payload ownership.");
  }

  private static void RunEntityLifecycle(World world, World other) {
    var entities = new Entity[1025];
    for (var index = 0; index < entities.Length; index++) entities[index] = world.Create();

    var populated = world.GetStatistics();
    Check(world.EntityCount == 1025 && populated.ChunkCount == 2 &&
          populated.ActivePayloadBytes == 32768 && populated.PeakPayloadBytes == 32768 &&
          populated.RetainedPayloadBytes == 0,
      "Entity creation did not allocate the expected native payloads.");

    VerifyWrongWorld(world, other, entities[0]);
    world.Destroy(entities[0]);
    VerifyStale(world, entities[0]);
    var recycled = world.Create();
    Check(recycled.Index == entities[0].Index && recycled.Generation != entities[0].Generation &&
          world.Exists(recycled) && world.Exists(entities[1023]),
      "Entity recycling or swap-back corrupted live handles.");

    VerifyStale(world, entities[0]);
    world.Destroy(recycled);
    for (var index = 1; index < entities.Length; index++) world.Destroy(entities[index]);

    var empty = world.GetStatistics();
    Check(world.EntityCount == 0 && empty.ChunkCount == 0 && empty.ActivePayloadBytes == 0 &&
          empty.RetainedPayloadBytes == 0 && empty.PeakPayloadBytes == 32768,
      "Destroy did not release all native payloads.");
  }

  private static void VerifyWrongWorld(World owner, World other, Entity entity) {
    var rejected = false;
    try {
      other.Destroy(entity);
    }
    catch (ArgumentException) {
      rejected = true;
    }

    Check(rejected && !other.Exists(entity) && other.EntityCount == 0 && owner.Exists(entity),
      "Cross-World entity access was not rejected.");
  }

  private static void VerifyStale(World world, Entity entity) {
    ExpectInvalidOperation(() => world.Destroy(entity));
    Check(!world.Exists(entity) && !world.Exists(default), "Stale or default entity access was not rejected.");
  }

  private static void Check(bool condition, string message) {
    if (!condition) {
      throw new InvalidOperationException(message);
    }
  }

  private static void ExpectInvalidOperation(Action action) {
    try {
      action();
    }
    catch (InvalidOperationException) {
      return;
    }

    throw new InvalidOperationException("Expected InvalidOperationException was not thrown.");
  }
}

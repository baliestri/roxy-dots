// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under zlib license.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.CompilerServices;

namespace Roxy.Entities.AotSmoke;

internal static class StorageSmoke {
  internal static void Run() {
    var runtime = new RuntimeBuilder()
      .RegisterComponent<SmokeComponents.Position>("Position")
      .RegisterComponent<SmokeComponents.Value<int>>("Value<int>")
      .RegisterTag<SmokeComponents.Player>("Player")
      .Build();

    if (runtime.Components.Count != 3 ||
        !runtime.Components.Contains<SmokeComponents.Position>() ||
        !runtime.Components.Contains<SmokeComponents.Value<int>>() ||
        !runtime.Components.Contains<SmokeComponents.Player>() ||
        runtime.Components.Contains<SmokeComponents.Value<long>>()) {
      throw new InvalidOperationException("Typed component registration failed.");
    }

    if (Unsafe.SizeOf<SmokeComponents.Position>() != 12 ||
        Unsafe.SizeOf<SmokeComponents.Value<int>>() != 4) {
      throw new InvalidOperationException("Concrete component sizes are incorrect.");
    }

    RunWorldLifecycle(runtime);
  }

  private static void RunWorldLifecycle(Runtime runtime) {
    using var first = runtime.CreateWorld();
    using var second = runtime.CreateWorld();
    if (first.Id == 0 ||
        first.Id == second.Id ||
        first.EntityCount != 0 ||
        first.GetStatistics() != new WorldStatistics(0, 0, 0, 1, 0, 0, 0, 0, 0)) {
      throw new InvalidOperationException("World identity or initial storage is incorrect.");
    }

    using var reader = first.Read();
    using var writer = second.Write();
    var rejected = false;
    try {
      first.Dispose();
    }
    catch (InvalidOperationException) {
      rejected = true;
    }

    if (!rejected ||
        first.EntityCount != 0) {
      throw new InvalidOperationException("Active access did not preserve the World lifetime.");
    }

    reader.Dispose();
    using (var exclusive = first.Write()) { }

    writer.Dispose();
    RunEntityLifecycle(first, second);
    first.Dispose();
    first.Dispose();
    rejected = false;
    try {
      first.Read();
    }
    catch (ObjectDisposedException) {
      rejected = true;
    }

    if (!rejected ||
        first.Id == 0) {
      throw new InvalidOperationException("Disposed World access was not rejected.");
    }
  }

  private static void RunEntityLifecycle(World world, World other) {
    var entities = new Entity[1025];
    for (var index = 0; index < entities.Length; index++) entities[index] = world.Create();

    var populated = world.GetStatistics();
    if (world.EntityCount != 1025 ||
        populated.ChunkCount != 2 ||
        populated.ActivePayloadBytes != 32768 ||
        populated.PeakPayloadBytes != 32768 ||
        populated.RetainedPayloadBytes != 0) {
      throw new InvalidOperationException("Entity creation did not allocate the expected native payloads.");
    }

    VerifyWrongWorld(world, other, entities[0]);
    world.Destroy(entities[0]);
    VerifyStale(world, entities[0]);
    var recycled = world.Create();
    if (recycled.Index != entities[0].Index ||
        recycled.Generation == entities[0].Generation ||
        !world.Exists(recycled) ||
        !world.Exists(entities[1023])) {
      throw new InvalidOperationException("Entity recycling or swap-back corrupted live handles.");
    }

    VerifyStale(world, entities[0]);
    world.Destroy(recycled);
    for (var index = 1; index < entities.Length; index++) world.Destroy(entities[index]);

    var empty = world.GetStatistics();
    if (world.EntityCount != 0 ||
        empty.ChunkCount != 0 ||
        empty.ActivePayloadBytes != 0 ||
        empty.RetainedPayloadBytes != 0 ||
        empty.PeakPayloadBytes != 32768) {
      throw new InvalidOperationException("Destroy did not release all native payloads.");
    }
  }

  private static void VerifyWrongWorld(World owner, World other, Entity entity) {
    var rejected = false;
    try {
      other.Destroy(entity);
    }
    catch (ArgumentException) {
      rejected = true;
    }

    if (!rejected ||
        other.Exists(entity) ||
        other.EntityCount != 0 ||
        !owner.Exists(entity)) {
      throw new InvalidOperationException("Cross-World entity access was not rejected.");
    }
  }

  private static void VerifyStale(World world, Entity entity) {
    var rejected = false;
    try {
      world.Destroy(entity);
    }
    catch (InvalidOperationException) {
      rejected = true;
    }

    if (!rejected ||
        world.Exists(entity) ||
        world.Exists(default)) {
      throw new InvalidOperationException("Stale or default entity access was not rejected.");
    }
  }
}

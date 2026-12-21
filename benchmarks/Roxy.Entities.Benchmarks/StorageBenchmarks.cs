// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using static Roxy.Entities.Benchmarks.BenchmarkComponents;

namespace Roxy.Entities.Benchmarks;

/// <summary>Immediate structural changes. Warm runs reuse archetypes, but releasing empty chunks may grow payload.</summary>
internal static class StorageBenchmarks {
  internal static void Run(bool quick) {
    int[] sizes = quick ? [1025] : [1025, 100_000];
    var samples = Program.Samples(quick);
    foreach (var size in sizes) {
      RunCreateDestroy(size, samples);
      RunAddRemove(size, samples);
      RunCreateAdd(size, samples);
    }
  }

  /// <summary>The immediate counterpart of recording and playing back a creation with one component.</summary>
  [SuppressMessage("ReSharper", "AccessToDisposedClosure",
    Justification =
      "BenchmarkMeasurement.Run invokes the delegates synchronously and returns before the World is disposed.")]
  private static void RunCreateAdd(int size, int samples) {
    using var world = CreateRuntime().CreateWorld();
    var entities = new Entity[size];
    var observer = new BenchmarkMeasurement.WorldObserver(world, samples);
    BenchmarkMeasurement.Run(FormattableString.Invariant($"storage/create-add n={size} (may grow payload)"), size * 2,
      samples, () =>
      {
        // The entities of the previous interval are destroyed outside the measurement.
        foreach (var entity in entities)
          if (world.Exists(entity)) {
            world.Destroy(entity);
          }

        observer.Before();
      }, () => CreateAdd(world, entities), () => world.EntityCount, size, observer.After);
    observer.Report();
  }

  private static void CreateAdd(World world, Entity[] entities) {
    var value = new Health(7);
    for (var index = 0; index < entities.Length; index++) {
      entities[index] = world.Create();
      world.Add(entities[index], in value);
    }
  }

  [SuppressMessage("ReSharper", "AccessToDisposedClosure",
    Justification =
      "BenchmarkMeasurement.Run invokes the delegates synchronously and returns before the World is disposed.")]
  private static void RunCreateDestroy(int size, int samples) {
    using var world = CreateRuntime().CreateWorld();
    var entities = new Entity[size];
    var observer = new BenchmarkMeasurement.WorldObserver(world, samples);
    BenchmarkMeasurement.Run(FormattableString.Invariant($"storage/create-destroy n={size}"), size * 2, samples,
      observer.Before, () => CreateDestroy(world, entities), () => world.EntityCount, 0, observer.After);
    observer.Report();
  }

  [SuppressMessage("ReSharper", "AccessToDisposedClosure",
    Justification =
      "BenchmarkMeasurement.Run invokes the delegates synchronously and returns before the World is disposed.")]
  private static void RunAddRemove(int size, int samples) {
    using var world = CreateRuntime().CreateWorld();
    var entities = new Entity[size];
    for (var index = 0; index < size; index++) {
      entities[index] = world.Create();
      world.Add(entities[index], new Position(new Vector3(index)));
    }

    var health = world.Query().Read<Health>().Prepare();
    var observer = new BenchmarkMeasurement.WorldObserver(world, samples);
    BenchmarkMeasurement.Run(FormattableString.Invariant($"storage/add-remove n={size} (may grow payload)"), size * 2,
      samples, observer.Before, () => AddRemove(world, entities), () => CountEntities(health) + world.EntityCount,
      size, observer.After);
    observer.Report();
  }

  private static void CreateDestroy(World world, Entity[] entities) {
    for (var index = 0; index < entities.Length; index++) entities[index] = world.Create();
    foreach (var entity in entities) world.Destroy(entity);
  }

  private static void AddRemove(World world, Entity[] entities) {
    var value = new Health(1);
    foreach (var entity in entities) world.Add(entity, in value);
    foreach (var entity in entities) world.Remove<Health>(entity);
  }

  private static long CountEntities(PreparedQuery query) {
    long count = 0;
    using var scope = query.Read();
    foreach (var chunk in scope) count += chunk.Count;
    return count;
  }
}

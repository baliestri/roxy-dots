// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Runtime.CompilerServices;
using Roxy.Entities.Serialization;
using static Roxy.Entities.Benchmarks.BenchmarkComponents;

namespace Roxy.Entities.Benchmarks;

/// <summary>
///   Recording and playback measured separately. Buffer reservation never reserves chunks, layouts or transition
///   plans, so structural playback may still grow payload; that growth is reported, not hidden.
/// </summary>
internal static class CommandBenchmarks {
  internal static void Run(bool quick) {
    int[] sizes = quick ? [1025] : [1025, 100_000];
    var samples = Program.Samples(quick);
    foreach (var size in sizes) {
      RunRecording(size, samples);
      RunSetPlayback(size, samples);
      RunStructuralPlayback(size, samples);
      RunCreation(size, samples);
      RunLinks(size, samples, false);
      RunLinks(size, samples, true);
    }
  }

  /// <summary>
  ///   Recording and playing back the creation of entities with one component, to compare with
  ///   <c>storage/create-add</c>.
  /// </summary>
  [SuppressMessage("ReSharper", "AccessToDisposedClosure",
    Justification =
      "BenchmarkMeasurement.Run invokes the delegates synchronously and returns before the buffer is disposed.")]
  private static void RunCreation(int size, int samples) {
    using var world = CreateRuntime().CreateWorld();
    using var commands = world.CreateCommandBuffer(size * 2, size * Unsafe.SizeOf<Health>());
    var deferred = new DeferredEntity[size];
    var value = new Health(7);
    var growth = commands.GetStatistics().GrowthEvents;
    BenchmarkMeasurement.Run(FormattableString.Invariant($"commands/record-create-add reserved n={size}"), size * 2,
      samples, commands.Reset, () => RecordSpawns(commands, deferred, in value), () => commands.GetStatistics().Count,
      size * 2L, static () => { });
    ReportBuffer(commands, commands.GetStatistics().GrowthEvents - growth);

    var health = world.Query().Read<Health>().Prepare();
    var observer = new BenchmarkMeasurement.WorldObserver(world, samples);
    BenchmarkMeasurement.Run(FormattableString.Invariant($"commands/playback-create-add n={size} (may grow payload)"),
      size * 2, samples, () =>
      {
        // The entities of the previous playback are destroyed and the commands recorded outside the interval.
        DestroySpawned(world, commands, deferred);
        commands.Reset();
        RecordSpawns(commands, deferred, in value);
        observer.Before();
      }, () => commands.Playback(), () => Applied(commands), size * 2L, observer.After);
    observer.Report();
    if (SumHealth(health) != (long)size * value.Value ||
        world.EntityCount != size) {
      throw new InvalidOperationException("Creation playback did not leave one entity per recorded creation.");
    }
  }

  /// <summary>
  ///   The creation of entities whose component holds a handle, which is looked at when it is recorded. The handle
  ///   names an entity that exists, or is a reference to the creation before, which playback replaces.
  /// </summary>
  [SuppressMessage("ReSharper", "AccessToDisposedClosure",
    Justification =
      "BenchmarkMeasurement.Run invokes the delegates synchronously and returns before the buffer is disposed.")]
  private static void RunLinks(int size, int samples, bool references) {
    using var world = CreateLinkRuntime().CreateWorld();
    using var commands = world.CreateCommandBuffer(size * 2, size * Unsafe.SizeOf<Link>());
    var deferred = new DeferredEntity[size];
    var existing = world.Create();
    var name = references ? "reference" : "handle";
    BenchmarkMeasurement.Run(FormattableString.Invariant($"commands/record-create-link {name} n={size}"), size * 2,
      samples, commands.Reset, () => RecordLinks(commands, deferred, existing, references),
      () => commands.GetStatistics().Count, size * 2L, static () => { });

    var observer = new BenchmarkMeasurement.WorldObserver(world, samples);
    BenchmarkMeasurement.Run(
      FormattableString.Invariant($"commands/playback-create-link {name} n={size} (may grow payload)"), size * 2,
      samples, () =>
      {
        DestroySpawned(world, commands, deferred);
        commands.Reset();
        RecordLinks(commands, deferred, existing, references);
        observer.Before();
      }, () => commands.Playback(), () => Applied(commands), size * 2L, observer.After);
    observer.Report();
    using var read = world.Read();
    for (var index = 0; index < size; index++) {
      var expected = references ? commands.Resolve(deferred[Math.Max(0, index - 1)]) : existing;
      if (read.Get<Link>(commands.Resolve(deferred[index])).Target != expected) {
        throw new InvalidOperationException("Playback left a link to another entity.");
      }
    }
  }

  private static Runtime CreateLinkRuntime()
    => new RuntimeBuilder().RegisterComponent<Link>(nameof(Link))
      .MapEntityReferences(static (ref Link link, EntityReferenceMap map) => link.Target = map.Map(link.Target))
      .Build();

  private static void RecordLinks(CommandBuffer commands, DeferredEntity[] deferred, Entity existing,
    bool references) {
    for (var index = 0; index < deferred.Length; index++) {
      deferred[index] = commands.Create();
      var target = references ? commands.Reference(deferred[Math.Max(0, index - 1)]) : existing;
      commands.Add(deferred[index], new Link(target));
    }
  }

  private static void RecordSpawns(CommandBuffer commands, DeferredEntity[] deferred, in Health value) {
    for (var index = 0; index < deferred.Length; index++) {
      deferred[index] = commands.Create();
      commands.Add(deferred[index], in value);
    }
  }

  private static void DestroySpawned(World world, CommandBuffer commands, DeferredEntity[] deferred) {
    foreach (var spawned in deferred)
      if (commands.TryResolve(spawned, out var entity)) {
        world.Destroy(entity);
      }
  }

  [SuppressMessage("ReSharper", "AccessToDisposedClosure",
    Justification =
      "BenchmarkMeasurement.Run invokes the delegates synchronously and returns before the buffers are disposed.")]
  private static void RunRecording(int size, int samples) {
    using var world = CreateRuntime().CreateWorld();
    var entities = CreateWithHealth(world, size);
    var value = new Health(7);
    using (var reserved = world.CreateCommandBuffer(size, size * Unsafe.SizeOf<Health>())) {
      var growth = reserved.GetStatistics().GrowthEvents;
      BenchmarkMeasurement.Run(FormattableString.Invariant($"commands/record-set reserved n={size}"), size, samples,
        reserved.Reset, () => RecordSets(reserved, entities, in value), () => reserved.GetStatistics().Count, size,
        static () => { });
      ReportBuffer(reserved, reserved.GetStatistics().GrowthEvents - growth);
    }

    CommandBuffer? expanding = null;
    try {
      // Reset replaces the buffer outside the interval so every sample records into empty capacity.
      BenchmarkMeasurement.Run(FormattableString.Invariant($"commands/record-set expanding n={size}"), size, samples,
        () =>
        {
          expanding?.Dispose();
          expanding = world.CreateCommandBuffer();
        }, () => RecordSets(expanding!, entities, in value), () => expanding!.GetStatistics().Count, size,
        static () => { });
      ReportBuffer(expanding!, expanding!.GetStatistics().GrowthEvents);
    }
    finally {
      expanding?.Dispose();
    }
  }

  [SuppressMessage("ReSharper", "AccessToDisposedClosure",
    Justification =
      "BenchmarkMeasurement.Run invokes the delegates synchronously and returns before the buffer is disposed.")]
  private static void RunSetPlayback(int size, int samples) {
    using var world = CreateRuntime().CreateWorld();
    var entities = CreateWithHealth(world, size);
    var health = world.Query().Read<Health>().Prepare();
    using var commands = world.CreateCommandBuffer(size, size * Unsafe.SizeOf<Health>());
    var value = new Health(3);
    var observer = new BenchmarkMeasurement.WorldObserver(world, samples);
    BenchmarkMeasurement.Run(FormattableString.Invariant($"commands/playback-set n={size}"), size, samples, () =>
    {
      RecordSets(commands, entities, in value);
      observer.Before();
    }, () => commands.Playback(), () => Applied(commands), size, observer.After);
    observer.Report();
    if (SumHealth(health) != (long)size * value.Value) {
      throw new InvalidOperationException("Set playback did not leave every entity with the recorded value.");
    }
  }

  [SuppressMessage("ReSharper", "AccessToDisposedClosure",
    Justification =
      "BenchmarkMeasurement.Run invokes the delegates synchronously and returns before the buffer is disposed.")]
  private static void RunStructuralPlayback(int size, int samples) {
    using var world = CreateRuntime().CreateWorld();
    var entities = new Entity[size];
    for (var index = 0; index < size; index++) {
      entities[index] = world.Create();
      world.Add(entities[index], new Position(new Vector3(index)));
    }

    var health = world.Query().Read<Health>().Prepare();
    using var commands = world.CreateCommandBuffer(size * 2, size * Unsafe.SizeOf<Health>());
    var observer = new BenchmarkMeasurement.WorldObserver(world, samples);
    BenchmarkMeasurement.Run(FormattableString.Invariant($"commands/playback-add-remove n={size} (may grow payload)"),
      size * 2, samples, () =>
      {
        RecordAddRemove(commands, entities);
        observer.Before();
      }, () => commands.Playback(), () => Applied(commands), size * 2L, observer.After);
    observer.Report();
    if (SumHealth(health) != 0 ||
        world.EntityCount != size) {
      throw new InvalidOperationException("Add/Remove playback did not restore the initial state.");
    }
  }

  private static Entity[] CreateWithHealth(World world, int size) {
    var entities = new Entity[size];
    for (var index = 0; index < size; index++) {
      entities[index] = world.Create();
      world.Add(entities[index], new Health(0));
    }

    return entities;
  }

  private static void RecordSets(CommandBuffer commands, Entity[] entities, in Health value) {
    commands.Reset();
    foreach (var entity in entities) commands.Set(entity, in value);
  }

  private static void RecordAddRemove(CommandBuffer commands, Entity[] entities) {
    commands.Reset();
    var value = new Health(1);
    foreach (var entity in entities) commands.Add(entity, in value);
    foreach (var entity in entities) commands.Remove<Health>(entity);
  }

  // A failed or partial playback yields a different count, which the harness rejects as a checksum mismatch.
  private static long Applied(CommandBuffer commands)
    => commands.LastResult is { Succeeded: true } result ? result.AppliedCount : -1;

  private static long SumHealth(PreparedQuery query) {
    long sum = 0;
    using var scope = query.Read();
    foreach (var chunk in scope) {
      foreach (var health in chunk.Read<Health>()) sum += health.Value;
    }

    return sum;
  }

  private static void ReportBuffer(CommandBuffer commands, long growth) {
    var statistics = commands.GetStatistics();
    Console.WriteLine(FormattableString.Invariant(
      $"  buffer growth={growth}; command capacity={statistics.CommandCapacity}; payload capacity={statistics.PayloadCapacity} B; recorded total={statistics.TotalRecorded}"));
  }
}

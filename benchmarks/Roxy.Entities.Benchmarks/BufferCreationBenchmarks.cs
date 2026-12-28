// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using Roxy.Entities.Serialization;

namespace Roxy.Entities.Benchmarks;

/// <summary>
///   Entities that get a buffer of eight integers with commands and with a blueprint, commands that append to it, and a
///   snapshot of them, with the elements inside the chunk and outside it. Everything is reported per entity.
/// </summary>
[SuppressMessage("ReSharper", "AccessToDisposedClosure",
  Justification =
    "BenchmarkMeasurement.Run invokes the delegates synchronously and returns before the World is disposed.")]
internal static class BufferCreationBenchmarks {
  private const int ELEMENTS = 8;

  internal static void Run(bool quick) {
    int[] sizes = quick ? [1025] : [1025, 100_000];
    var samples = Program.Samples(quick);
    foreach (var size in sizes) {
      Run<Inline>("inline", size, samples);
      Run<Outside>("outside", size, samples);
    }
  }

  private static void Run<T>(string place, int size, int samples) where T : unmanaged, IBufferElement {
    var runtime = CreateRuntime();
    var name = FormattableString.Invariant($"{place} n={size}");
    RunPlayback<T>(runtime, name, size, samples);
    RunAppend<T>(runtime, name, size, samples);
    RunBlueprintMany<T>(runtime, name, size, samples);
    RunSnapshot<T>(runtime, name, size, samples);
  }

  private static Runtime CreateRuntime()
    => new RuntimeBuilder()
      .RegisterBuffer<Inline>(nameof(Inline), inlineCapacity: ELEMENTS)
      .RegisterBuffer<Outside>(nameof(Outside), inlineCapacity: 0)
      .Build();

  private static void Measure(string name, int size, int samples, Action reset, Action body, Func<long> checksum)
    => BenchmarkMeasurement.Run($"buffer-entity/{name}", size, samples, reset, body, checksum,
      (long)size * ELEMENTS * (ELEMENTS - 1) / 2, static () => { });

  private static void RunPlayback<T>(Runtime runtime, string name, int size, int samples)
    where T : unmanaged, IBufferElement {
    using var world = runtime.CreateWorld();
    using var commands = world.CreateCommandBuffer(size * 2, size * ELEMENTS * sizeof(int));
    var query = world.Query().Read<T>().Prepare();
    var elements = Elements<T>();
    Measure("create-playback " + name, size, samples, () =>
    {
      DestroyAll(world, query);
      commands.Reset();
      for (var index = 0; index < size; index++) commands.AddBuffer(commands.Create(), elements);
    }, () => commands.Playback(), () => Sum<T>(query));
  }

  // Half of the elements are there before the interval, and there is room for the rest.
  private static void RunAppend<T>(Runtime runtime, string name, int size, int samples)
    where T : unmanaged, IBufferElement {
    using var world = runtime.CreateWorld();
    using var commands = world.CreateCommandBuffer(size, size * ELEMENTS * sizeof(int));
    var query = world.Query().Read<T>().Prepare();
    var elements = Elements<T>();
    world.Blueprint().AddBuffer(elements).Prepare().CreateMany(size).Dispose();
    var writer = world.Query().Write<T>().Prepare();
    Measure("append-playback " + name, size, samples, () =>
    {
      commands.Reset();
      using var scope = writer.Write();
      foreach (var chunk in scope) {
        var buffers = chunk.WriteBuffers<T>();
        for (var row = 0; row < buffers.Count; row++) {
          buffers[row].Resize(ELEMENTS / 2);
          commands.AppendToBuffer(chunk.Entities[row], elements.AsSpan(ELEMENTS / 2));
        }
      }
    }, () => commands.Playback(), () => Sum<T>(query));
  }

  private static void RunBlueprintMany<T>(Runtime runtime, string name, int size, int samples)
    where T : unmanaged, IBufferElement {
    using var world = runtime.CreateWorld();
    var query = world.Query().Read<T>().Prepare();
    var blueprint = world.Blueprint().AddBuffer(Elements<T>()).Prepare();
    Measure("blueprint-many " + name, size, samples, () => DestroyAll(world, query),
      () => blueprint.CreateMany(size).Dispose(), () => Sum<T>(query));
  }

  private static void RunSnapshot<T>(Runtime runtime, string name, int size, int samples)
    where T : unmanaged, IBufferElement {
    using var source = runtime.CreateWorld();
    source.Blueprint().AddBuffer(Elements<T>()).Prepare().CreateMany(size).Dispose();
    var query = source.Query().Read<T>().Prepare();
    var writer = new ArrayBufferWriter<byte>();
    Measure("snapshot-write " + name, size, samples, writer.Clear, () => WorldSnapshot.Write(source, writer),
      () => Sum<T>(query));

    var snapshot = writer.WrittenMemory;
    var target = runtime.CreateWorld();
    try {
      // The previous target is disposed and a new, empty one created outside the interval.
      Measure("snapshot-read " + name, size, samples, () =>
      {
        target.Dispose();
        target = runtime.CreateWorld();
      }, () => WorldSnapshot.Read(target, snapshot.Span), () => Sum<T>(target.Query().Read<T>().Prepare()));
    }
    finally {
      target.Dispose();
    }
  }

  // The values 0 to 7.
  private static T[] Elements<T>() where T : unmanaged, IBufferElement
    => [.. Enumerable.Range(0, ELEMENTS).Select(static value => Unsafe.BitCast<int, T>(value))];

  private static void DestroyAll(World world, PreparedQuery query) {
    var entities = new List<Entity>();
    using (var scope = query.Read()) {
      foreach (var chunk in scope) entities.AddRange(chunk.Entities);
    }

    foreach (var entity in entities) world.Destroy(entity);
  }

  private static long Sum<T>(PreparedQuery query) where T : unmanaged, IBufferElement {
    long sum = 0;
    using var scope = query.Read();
    foreach (var chunk in scope) {
      var buffers = chunk.ReadBuffers<T>();
      for (var row = 0; row < buffers.Count; row++)
        foreach (var element in buffers[row].AsReadOnlySpan())
          sum += Unsafe.BitCast<T, int>(element);
    }

    return sum;
  }

  [BufferElement(InlineCapacity = ELEMENTS)]
  [SuppressMessage("ReSharper", "NotAccessedPositionalProperty.Local",
    Justification = "Both elements are read as the integers they hold, so that one scenario serves the two.")]
  private readonly record struct Inline(int Value) : IBufferElement;

  [BufferElement(InlineCapacity = 0)]
  [SuppressMessage("ReSharper", "NotAccessedPositionalProperty.Local",
    Justification = "Both elements are read as the integers they hold, so that one scenario serves the two.")]
  private readonly record struct Outside(int Value) : IBufferElement;
}

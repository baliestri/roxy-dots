// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;

namespace Roxy.Entities.Benchmarks;

/// <summary>
///   Destroying entities with two components, when one of them is a cleanup component and when neither is. The first
///   entities are only gone after the component is removed, so that is timed too.
/// </summary>
[SuppressMessage("ReSharper", "AccessToDisposedClosure",
  Justification =
    "BenchmarkMeasurement.Run invokes the delegates synchronously and returns before the World is disposed.")]
internal static class CleanupBenchmarks {
  internal static void Run(bool quick) {
    int[] sizes = quick ? [1025] : [1025, 100_000];
    var samples = Program.Samples(quick);
    foreach (var size in sizes) {
      Measure<Plain>(FormattableString.Invariant($"destroy n={size}"), size, samples, static (world, _, entities) =>
      {
        foreach (var entity in entities) world.Destroy(entity);
      });
      Measure<Held>(FormattableString.Invariant($"destroy-remove n={size}"), size, samples,
        static (world, _, entities) =>
        {
          foreach (var entity in entities) world.Destroy(entity);
          foreach (var entity in entities) world.Remove<Held>(entity);
        });
      Measure<Plain>(FormattableString.Invariant($"destroy playback n={size}"), size, samples,
        static (_, commands, entities) =>
        {
          foreach (var entity in entities) commands.Destroy(entity);
          commands.Playback();
        });
      Measure<Held>(FormattableString.Invariant($"destroy-remove playback n={size}"), size, samples,
        static (_, commands, entities) =>
        {
          foreach (var entity in entities) commands.Destroy(entity);
          foreach (var entity in entities) commands.Remove<Held>(entity);
          commands.Playback();
        });
    }
  }

  private static void Measure<T>(string name, int size, int samples, Action<World, CommandBuffer, Entity[]> body)
    where T : unmanaged, IComponent {
    using var world = new RuntimeBuilder().RegisterComponent<Data>(nameof(Data)).RegisterComponent<Plain>(nameof(Plain))
      .RegisterComponent<Held>(nameof(Held)).Build().CreateWorld();
    using var commands = world.CreateCommandBuffer(2 * size);
    var blueprint = world.Blueprint().Add<Data>().Add<T>().Prepare();
    var entities = new Entity[size];
    BenchmarkMeasurement.Run($"cleanup/{name}", size, samples, () =>
      {
        commands.Reset();
        for (var index = 0; index < size; index++) entities[index] = blueprint.Create();
      }, () => body(world, commands, entities), () => world.EntityCount + world.GetStatistics().AwaitingCleanupCount, 0,
      static () => { });
  }

  [Component]
  [StructLayout(LayoutKind.Sequential, Size = 16)]
  private struct Data : IComponent;

  [Component]
  [StructLayout(LayoutKind.Sequential, Size = 8)]
  private struct Plain : IComponent;

  [Component]
  [StructLayout(LayoutKind.Sequential, Size = 8)]
  private struct Held : ICleanupComponent;
}

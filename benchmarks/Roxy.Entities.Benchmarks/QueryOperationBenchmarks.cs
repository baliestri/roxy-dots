// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;

namespace Roxy.Entities.Benchmarks;

/// <summary>
///   Changing every entity of a query, and the same change by traversing it, recording a command for each entity, and
///   playing the commands back. The playback is also timed without the recording. Then questions, next to a traversal
///   that counts.
/// </summary>
[SuppressMessage("ReSharper", "AccessToDisposedClosure",
  Justification =
    "BenchmarkMeasurement.Run invokes the delegates synchronously and returns before the World is disposed.")]
internal static class QueryOperationBenchmarks {
  internal static void Run(bool quick) {
    int[] sizes = quick ? [10_000] : [10_000, 100_000];
    var samples = Program.Samples(quick);
    foreach (var size in sizes) {
      Measure("destroy", false, size, size, samples, static (world, query) => world.Destroy(query),
        static (commands, entity) => commands.Destroy(entity), 0);
      Measure("add-tag", false, size, size, samples, static (world, query) => world.Add<Marked>(query),
        static (commands, entity) => commands.Add<Marked>(entity), size);
      Measure("add-value", false, size, size, samples, static (world, query) => world.Add(query, new Extra()),
        static (commands, entity) => commands.Add(entity, new Extra()), size);
      Measure("add-value-half", true, size, size / 2, samples, static (world, query) => world.Add(query, new Extra()),
        static (commands, entity) => commands.Add(entity, new Extra()), size);
      Measure("remove-value", false, size, size, samples, static (world, query) => world.Remove<Second>(query),
        static (commands, entity) => commands.Remove<Second>(entity), size);
      Ask(size, samples);
    }
  }

  // With half of them, every other row of each chunk is selected.
  private static void Measure(string name, bool half, int size, int selected, int samples,
    Action<World, PreparedQuery> change, Action<CommandBuffer, Entity> record, long left) {
    using var world = CreateWorld();
    using var commands = world.CreateCommandBuffer(size, size * 16);
    var blueprint = half
      ? world.Blueprint().Add<First>().Add<Second>().Add<Active>().Prepare()
      : world.Blueprint().Add<First>().Add<Second>().Prepare();
    var query = half
      ? world.Query().All<First>().All<Active>().Prepare()
      : world.Query().All<First>().Prepare();
    var all = world.Query().All<First>().Prepare();

    Time("query", () => change(world, query), static () => { });
    Time("record-playback", RecordAndPlay, static () => { });
    Time("playback", () => commands.Playback(), Record);

    void Time(string way, Action body, Action prepare) {
      BenchmarkMeasurement.Run(FormattableString.Invariant($"query-operations/{name} {way} n={size}"), selected,
        samples,
        () =>
        {
          Reset(world, all, blueprint, size, half);
          commands.Reset();
          prepare();
        }, body, () => all.Count(), left, static () => { });
    }

    void RecordAndPlay() {
      Record();
      commands.Playback();
    }

    void Record() {
      using var scope = query.Read();
      foreach (var chunk in scope) {
        var rows = chunk.SelectedRows();
        var entities = chunk.Entities;
        for (var row = 0; row < entities.Length; row++)
          if (rows.Contains(row)) {
            record(commands, entities[row]);
          }
      }
    }
  }

  private static void Ask(int size, int samples) {
    using var world = CreateWorld();
    var blueprint = world.Blueprint().Add<First>().Add<Second>().Add<Active>().Prepare();
    var plain = world.Query().All<First>().Prepare();
    var filtered = world.Query().All<First>().All<Active>().Prepare();
    Reset(world, plain, blueprint, size, true);
    // Asked many times, because once is too short to be timed. Reported per question.
    const int TIMES = 1000;
    long total = 0;
    Time("count", size, () => total += plain.Count());
    Time("count-half", size / 2, () => total += filtered.Count());
    Time("count-half traversal", size / 2, () =>
    {
      using var scope = filtered.Read();
      foreach (var chunk in scope) {
        var rows = chunk.SelectedRows();
        for (var row = 0; row < chunk.Count; row++) total += rows.Contains(row) ? 1 : 0;
      }
    });
    Time("is-empty", 0, () => total += filtered.IsEmpty() ? 1 : 0);

    void Time(string name, long answer, Action question) {
      BenchmarkMeasurement.Run(FormattableString.Invariant($"query-operations/{name} n={size}"), TIMES, samples,
        () => total = 0, () =>
        {
          for (var index = 0; index < TIMES; index++) question();
        }, () => total, answer * TIMES, static () => { });
    }
  }

  private static void Reset(World world, PreparedQuery all, EntityBlueprint blueprint, int size, bool half) {
    world.Destroy(all);
    blueprint.CreateMany(size).Dispose();
    if (!half) {
      return;
    }

    var disabled = new List<Entity>(size / 2);
    using (var scope = all.Read()) {
      foreach (var chunk in scope)
        for (var row = 1; row < chunk.Count; row += 2)
          disabled.Add(chunk.Entities[row]);
    }

    using var write = world.Write();
    foreach (var entity in disabled) write.SetEnabled<Active>(entity, false);
  }

  private static World CreateWorld()
    => new RuntimeBuilder().RegisterComponent<First>(nameof(First)).RegisterComponent<Second>(nameof(Second))
      .RegisterComponent<Extra>(nameof(Extra)).RegisterComponent<Active>(nameof(Active))
      .RegisterTag<Marked>(nameof(Marked)).Build().CreateWorld();

  [Component]
  [StructLayout(LayoutKind.Sequential, Size = 16)]
  private struct First : IComponent;

  [Component]
  [StructLayout(LayoutKind.Sequential, Size = 8)]
  private struct Second : IComponent;

  [Component]
  [StructLayout(LayoutKind.Sequential, Size = 8)]
  private struct Extra : IComponent;

  [Component]
  [StructLayout(LayoutKind.Sequential, Size = 4)]
  private struct Active : IEnableableComponent;

  [Tag]
  private readonly record struct Marked : IComponent;
}

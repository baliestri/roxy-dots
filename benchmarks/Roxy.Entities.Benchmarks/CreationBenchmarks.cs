// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using static Roxy.Entities.Benchmarks.BenchmarkComponents;

namespace Roxy.Entities.Benchmarks;

/// <summary>
///   Creating entities with one, three, and six components, reported per entity. The payload growth of each sample
///   shows how many chunks were allocated on the way, next to the chunks the entities end up in.
/// </summary>
internal static class CreationBenchmarks {
  internal static void Run(bool quick) {
    int[] sizes = quick ? [1025] : [1025, 100_000];
    var samples = Program.Samples(quick);
    foreach (var size in sizes) {
      foreach (var components in (int[])[1, 3, 6]) {
        RunImmediate(size, components, samples);
        RunPlayback(size, components, samples);
        RunBlueprint(size, components, samples);
        RunBlueprintMany(size, components, samples);
      }
    }
  }

  [SuppressMessage("ReSharper", "AccessToDisposedClosure",
    Justification =
      "BenchmarkMeasurement.Run invokes the delegates synchronously and returns before the World is disposed.")]
  private static void RunImmediate(int size, int components, int samples) {
    using var world = CreateCreationRuntime().CreateWorld();
    var entities = new Entity[size];
    var health = world.Query().Read<Health>().Prepare();
    var observer = new BenchmarkMeasurement.WorldObserver(world, samples);
    BenchmarkMeasurement.Run(FormattableString.Invariant($"creation/world-create-add components={components} n={size}"),
      size, samples, () =>
      {
        DestroyAll(world, health);
        observer.Before();
      }, () => CreateAdd(world, entities, components), () => SumHealth(health), Expected(size), observer.After);
    observer.Report();
  }

  [SuppressMessage("ReSharper", "AccessToDisposedClosure",
    Justification =
      "BenchmarkMeasurement.Run invokes the delegates synchronously and returns before the buffer is disposed.")]
  private static void RunPlayback(int size, int components, int samples) {
    using var world = CreateCreationRuntime().CreateWorld();
    using var commands = world.CreateCommandBuffer(size * (components + 1), size * 64);
    var health = world.Query().Read<Health>().Prepare();
    var observer = new BenchmarkMeasurement.WorldObserver(world, samples);
    BenchmarkMeasurement.Run(FormattableString.Invariant($"creation/playback components={components} n={size}"), size,
      samples, () =>
      {
        // The entities of the previous sample are destroyed and the commands recorded outside the interval.
        DestroyAll(world, health);
        commands.Reset();
        for (var index = 0; index < size; index++) Record(commands, index, components);
        observer.Before();
      }, () => commands.Playback(), () => SumHealth(health), Expected(size), observer.After);
    observer.Report();
  }

  [SuppressMessage("ReSharper", "AccessToDisposedClosure",
    Justification =
      "BenchmarkMeasurement.Run invokes the delegates synchronously and returns before the World is disposed.")]
  private static void RunBlueprint(int size, int components, int samples) {
    using var world = CreateCreationRuntime().CreateWorld();
    var blueprint = Describe(world, components);
    var health = world.Query().Read<Health>().Prepare();
    var observer = new BenchmarkMeasurement.WorldObserver(world, samples);
    BenchmarkMeasurement.Run(FormattableString.Invariant($"creation/blueprint components={components} n={size}"), size,
      samples, () =>
      {
        DestroyAll(world, health);
        observer.Before();
      }, () => CreateFrom(blueprint, size, components), () => SumHealth(health), Expected(size), observer.After);
    observer.Report();
  }

  [SuppressMessage("ReSharper", "AccessToDisposedClosure",
    Justification =
      "BenchmarkMeasurement.Run invokes the delegates synchronously and returns before the World is disposed.")]
  private static void RunBlueprintMany(int size, int components, int samples) {
    using var world = CreateCreationRuntime().CreateWorld();
    var blueprint = Describe(world, components);
    var health = world.Query().Read<Health>().Prepare();
    var observer = new BenchmarkMeasurement.WorldObserver(world, samples);
    BenchmarkMeasurement.Run(FormattableString.Invariant($"creation/blueprint-many components={components} n={size}"),
      size, samples, () =>
      {
        DestroyAll(world, health);
        observer.Before();
      }, () => FillMany(blueprint, size, components), () => SumHealth(health), Expected(size), observer.After);
    observer.Report();
  }

  private static EntityBlueprint Describe(World world, int components) {
    var builder = world.Blueprint().Add<Health>();
    if (components >= 3) {
      builder.Add<Position>().Add(new Velocity(Vector3.One));
    }

    if (components >= 6) {
      builder.Add(new Scale(1)).Add(new Lifetime(2)).Add(new Team(3));
    }

    return builder.Prepare();
  }

  private static void CreateFrom(EntityBlueprint blueprint, int size, int components) {
    if (components == 1) {
      for (var index = 0; index < size; index++) blueprint.Create(new Health(index));
      return;
    }

    for (var index = 0; index < size; index++)
      blueprint.Create(new Health(index), new Position(new Vector3(index)));
  }

  private static void FillMany(EntityBlueprint blueprint, int size, int components) {
    var next = 0;
    using var rows = blueprint.CreateMany(size);
    foreach (var chunk in rows) {
      var health = chunk.Write<Health>();
      for (var row = 0; row < health.Length; row++) health[row] = new Health(next + row);
      if (components != 1) {
        var positions = chunk.Write<Position>();
        for (var row = 0; row < positions.Length; row++) positions[row] = new Position(new Vector3(next + row));
      }

      next += health.Length;
    }
  }

  private static void CreateAdd(World world, Entity[] entities, int components) {
    for (var index = 0; index < entities.Length; index++) {
      var entity = world.Create();
      entities[index] = entity;
      world.Add(entity, new Health(index));
      if (components == 1) {
        continue;
      }

      world.Add(entity, new Position(new Vector3(index)));
      world.Add(entity, new Velocity(Vector3.One));
      if (components == 3) {
        continue;
      }

      world.Add(entity, new Scale(1));
      world.Add(entity, new Lifetime(2));
      world.Add(entity, new Team(3));
    }
  }

  private static void Record(CommandBuffer commands, int index, int components) {
    var entity = commands.Create();
    commands.Add(entity, new Health(index));
    if (components == 1) {
      return;
    }

    commands.Add(entity, new Position(new Vector3(index)));
    commands.Add(entity, new Velocity(Vector3.One));
    if (components == 3) {
      return;
    }

    commands.Add(entity, new Scale(1));
    commands.Add(entity, new Lifetime(2));
    commands.Add(entity, new Team(3));
  }

  private static Runtime CreateCreationRuntime()
    => new RuntimeBuilder()
      .RegisterComponent<Position>(nameof(Position))
      .RegisterComponent<Velocity>(nameof(Velocity))
      .RegisterComponent<Health>(nameof(Health))
      .RegisterComponent<Scale>(nameof(Scale))
      .RegisterComponent<Lifetime>(nameof(Lifetime))
      .RegisterComponent<Team>(nameof(Team))
      .Build();

  private static void DestroyAll(World world, PreparedQuery query) {
    var entities = new List<Entity>();
    using (var scope = query.Read()) {
      foreach (var chunk in scope) entities.AddRange(chunk.Entities);
    }

    foreach (var entity in entities) world.Destroy(entity);
  }

  private static long SumHealth(PreparedQuery query) {
    long sum = 0;
    using var scope = query.Read();
    foreach (var chunk in scope) {
      foreach (var health in chunk.Read<Health>()) sum += health.Value;
    }

    return sum;
  }

  private static long Expected(int size)
    => size * (size - 1L) / 2;

  [Component]
  internal struct Scale(float value) : IComponent {
    [SuppressMessage("ReSharper", "UnusedMember.Global",
      Justification = "The value is only written, to give the component a column.")]
    public float Value = value;
  }

  [Component]
  internal struct Lifetime(float value) : IComponent {
    [SuppressMessage("ReSharper", "UnusedMember.Global",
      Justification = "The value is only written, to give the component a column.")]
    public float Value = value;
  }

  [Component]
  internal struct Team(int value) : IComponent {
    [SuppressMessage("ReSharper", "UnusedMember.Global",
      Justification = "The value is only written, to give the component a column.")]
    public int Value = value;
  }
}

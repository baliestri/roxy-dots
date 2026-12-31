// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Roxy.Entities.Serialization;
using static Roxy.Entities.Benchmarks.BenchmarkComponents;
using static Roxy.Entities.Benchmarks.CreationBenchmarks;

namespace Roxy.Entities.Benchmarks;

/// <summary>
///   Copies of one entity next to entities with the same components created from a blueprint, many at once and one by one:
///   with one, three, and six components, with a buffer outside the chunk, and with a reference to itself, which each copy
///   replaces with its own handle. Then groups of five entities, and copies recorded in a command buffer. Everything is
///   reported per entity created.
/// </summary>
[SuppressMessage("ReSharper", "AccessToDisposedClosure",
  Justification =
    "BenchmarkMeasurement.Run invokes the delegates synchronously and returns before the World is disposed.")]
internal static class CloneBenchmarks {
  private const int MEMBERS = 5;
  private const int VALUE = 3;

  internal static void Run(bool quick) {
    int[] sizes = quick ? [1025] : [1025, 100_000];
    var samples = Program.Samples(quick);
    foreach (var size in sizes) {
      foreach (var components in (int[])[1, 3, 6])
        Compare(FormattableString.Invariant($"components={components}"), size, samples,
          world => Describe(world, components), static (_, _) => { });
      Compare("buffer", size, samples,
        static world => world.Blueprint().Add(new Health(VALUE)).AddBuffer(new Item[8]).Prepare(),
        static (_, _) => { });
      Compare("self-reference", size, samples,
        static world => world.Blueprint().Add(new Health(VALUE)).Add<Self>().Prepare(), static (world, source) =>
        {
          using var write = world.Write();
          write.Set(source, new Self { Value = source });
        });
      RunGroups(size, samples);
    }
  }

  // Both start from a World with only the source, so they fill the same chunks.
  private static void Compare(string name, int size, int samples, Func<World, EntityBlueprint> describe,
    Action<World, Entity> prepare) {
    using var world = CreateCloneRuntime().CreateWorld();
    using var commands = world.CreateCommandBuffer(size);
    var blueprint = describe(world);
    var everything = world.Query().Prepare();
    var health = world.Query().Read<Health>().Prepare();
    var source = default(Entity);

    Measure("create-many", static () => { }, () => blueprint.CreateMany(size).Dispose());
    Measure("clone-many", static () => { }, () => world.CloneMany(source, size).Dispose());
    Measure("create", static () => { }, () =>
    {
      for (var index = 0; index < size; index++) blueprint.Create();
    });
    Measure("clone", static () => { }, () =>
    {
      for (var index = 0; index < size; index++) world.Clone(source);
    });
    Measure("record", commands.Reset, Record, () => commands.Playback());
    Measure("playback", () =>
    {
      commands.Reset();
      Record();
    }, () => commands.Playback());

    void Record() {
      for (var index = 0; index < size; index++) commands.Clone(source);
    }

    void Measure(string way, Action reset, Action body, Action? finish = null) {
      BenchmarkMeasurement.Run(FormattableString.Invariant($"clone/{way} {name} n={size}"), size, samples, () =>
      {
        world.Destroy(everything);
        source = blueprint.Create();
        prepare(world, source);
        reset();
      }, body, () =>
      {
        finish?.Invoke();
        return SumHealth(health);
      }, (size + 1L) * VALUE, static () => { });
    }
  }

  // A tank that lists its four wheels, each of which names the tank.
  private static void RunGroups(int size, int samples) {
    using var world = CreateCloneRuntime().CreateWorld();
    var everything = world.Query().Prepare();
    var health = world.Query().Read<Health>().Prepare();
    var source = default(Entity);
    var groups = size / MEMBERS;

    Measure("clone-many", () => world.CloneMany(source, groups).Dispose());
    Measure("clone", () =>
    {
      for (var index = 0; index < groups; index++) world.Clone(source);
    });

    void Measure(string way, Action body) {
      BenchmarkMeasurement.Run(FormattableString.Invariant($"clone/{way} group-of-five n={size}"), size, samples,
        () =>
        {
          world.Destroy(everything);
          source = CreateGroup(world);
        }, body, () => SumHealth(health), (groups + 1L) * MEMBERS * VALUE, static () => { });
    }
  }

  private static Entity CreateGroup(World world) {
    var tank = world.Create();
    world.Add(tank, new Health(VALUE));
    var wheels = new Wheel[MEMBERS - 1];
    for (var index = 0; index < wheels.Length; index++) {
      wheels[index].Value = world.Create();
      world.Add(wheels[index].Value, new Health(VALUE));
      world.Add(wheels[index].Value, new Self { Value = tank });
    }

    world.AddBuffer(tank, wheels);
    return tank;
  }

  private static EntityBlueprint Describe(World world, int components) {
    var builder = world.Blueprint().Add(new Health(VALUE));
    if (components >= 3) {
      builder.Add<Position>().Add(new Velocity(Vector3.One));
    }

    if (components >= 6) {
      builder.Add(new Scale(1)).Add(new Lifetime(2)).Add(new Team(3));
    }

    return builder.Prepare();
  }

  private static Runtime CreateCloneRuntime()
    => new RuntimeBuilder()
      .RegisterComponent<Position>(nameof(Position))
      .RegisterComponent<Velocity>(nameof(Velocity))
      .RegisterComponent<Health>(nameof(Health))
      .RegisterComponent<Scale>(nameof(Scale))
      .RegisterComponent<Lifetime>(nameof(Lifetime))
      .RegisterComponent<Team>(nameof(Team))
      .RegisterComponent<Self>(nameof(Self))
      .RegisterBuffer<Item>(nameof(Item), inlineCapacity: 0)
      .RegisterBuffer<Wheel>(nameof(Wheel), inlineCapacity: MEMBERS - 1)
      .MapEntityReferences(static (ref Self self, EntityReferenceMap map) => self.Value = map.Map(self.Value))
      .MapEntityReferences(static (ref Wheel wheel, EntityReferenceMap map) => wheel.Value = map.Map(wheel.Value))
      .Build();

  private static long SumHealth(PreparedQuery query) {
    long sum = 0;
    using var scope = query.Read();
    foreach (var chunk in scope) {
      foreach (var health in chunk.Read<Health>()) sum += health.Value;
    }

    return sum;
  }

  [Component]
  private struct Self : IComponent {
    public Entity Value;
  }

  [BufferElement(InlineCapacity = 0)]
  [SuppressMessage("ReSharper", "NotAccessedPositionalProperty.Local",
    Justification = "The value is never read. It gives the elements a size.")]
  private readonly record struct Item(int Value) : IBufferElement;

  [BufferElement(InlineCapacity = MEMBERS - 1)]
  private struct Wheel : IBufferElement, ILinkComponent {
    public Entity Value;
  }
}

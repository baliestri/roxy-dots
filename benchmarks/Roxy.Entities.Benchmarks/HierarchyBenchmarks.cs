// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Roxy.Entities.Transforms;

namespace Roxy.Entities.Benchmarks;

/// <summary>
///   One run of the transform system over entities without parents, hierarchies of four, one parent of all the others,
///   and one deep chain, when nothing
///   moved, when one in a hundred did, and when all did. A loop over arrays that computes everything, parents first, is
///   the reference. Then attaching every child, destroying every parent, and cloning a hierarchy of four. All of them are
///   reported per entity.
/// </summary>
[SuppressMessage("ReSharper", "AccessToDisposedClosure",
  Justification =
    "BenchmarkMeasurement.Run invokes the delegates synchronously and returns before the World is disposed.")]
internal static class HierarchyBenchmarks {
  private const int MEMBERS = 4;

  internal static void Run(bool quick) {
    int[] sizes = quick ? [10_000] : [10_000, 100_000];
    var samples = Program.Samples(quick);
    using var pool = new WorkerPool(Math.Max(1, Environment.ProcessorCount - 1));
    foreach (var size in sizes) {
      Move("flat", size, samples, null, static _ => -1, static index => index % 100 == 0);
      Move("flat", size, samples, pool, static _ => -1, static index => index % 100 == 0);
      // A root, two children, and a child of the second one. One root in a hundred moves.
      Move("small", size, samples, null, ParentInSmall, static index => index % (100 * MEMBERS) == 0);
      Move("wide", size, samples, null, static index => index == 0 ? -1 : 0, static index => index % 100 == 1);
      // The part of the chain that hangs from the one that moved is a hundredth of it.
      Move("chain", size, samples, null, static index => index - 1, index => index == size - size / 100);
      Restructure(size, samples);
    }
  }

  private static int ParentInSmall(int index)
    => (index % MEMBERS) switch { 0 => -1, 3 => index - 1, var member => index - member };

  private static void Move(string shape, int size, int samples, WorkerPool? workers, Func<int, int> parentOf,
    Func<int, bool> movesAlone) {
    using var world = CreateWorld(workers);
    var system = TransformSystem.Prepare(world);
    var reference = new Reference(size, parentOf);
    var entities = Populate(world, size, reference);
    system.Run();
    var threads = workers is null ? "" : FormattableString.Invariant($" workers={workers.Workers}");
    var step = 0;

    const int PASSES = 100;
    if (workers is null) {
      Time("loop", 1, () => Displace(static _ => true), reference.Compute);
    }

    Time("idle", PASSES, static () => { }, () =>
    {
      for (var pass = 0; pass < PASSES; pass++) system.Run();
    });
    Time("moving-1%", 1, () => Displace(movesAlone), system.Run);
    Time("moving-all", 1, () => Displace(static _ => true), system.Run);

    // What is being timed runs after the other one, so both have moved when they are compared.
    void Time(string name, int passes, Action reset, Action body) {
      BenchmarkMeasurement.Run(FormattableString.Invariant($"hierarchy/{shape} {name}{threads} n={size}"),
        size * passes, samples, reset, body, () =>
        {
          system.Run();
          reference.Compute();
          return CountDifferences(world, entities, reference);
        }, 0, static () => { });
    }

    void Displace(Func<int, bool> moves) {
      step++;
      using var write = world.Write();
      for (var index = 0; index < size; index++)
        if (moves(index)) {
          reference.Locals[index].Position.Y = step % 100;
          write.Set(entities[index], reference.Locals[index]);
        }
    }
  }

  private static void Restructure(int size, int samples) {
    using var world = CreateWorld(null);
    var system = TransformSystem.Prepare(world);
    var reference = new Reference(size, ParentInSmall);
    var everything = world.Query().Prepare();
    var entities = Array.Empty<Entity>();
    BenchmarkMeasurement.Run(FormattableString.Invariant($"hierarchy/small attach n={size}"), size, samples, () =>
    {
      Clear();
      entities = Populate(world, size, reference);
    }, system.Run, () =>
    {
      reference.Compute();
      return CountDifferences(world, entities, reference);
    }, 0, static () => { });
    BenchmarkMeasurement.Run(FormattableString.Invariant($"hierarchy/small destroy n={size}"), size, samples, () =>
    {
      Clear();
      entities = Populate(world, size, reference);
      system.Run();
      for (var index = 0; index < size; index += MEMBERS) world.Destroy(entities[index]);
    }, system.Run, () => world.EntityCount + world.GetStatistics().AwaitingCleanupCount, 0, static () => { });
    // The next run of the system is not part of it.
    BenchmarkMeasurement.Run(FormattableString.Invariant($"hierarchy/small clone n={size}"), size, samples, () =>
      {
        Clear();
        entities = Populate(world, MEMBERS, reference);
        system.Run();
      }, () => world.CloneMany(entities[0], size / MEMBERS).Dispose(), () => world.EntityCount, size + MEMBERS,
      static () => { });

    void Clear() {
      world.Destroy(everything);
      system.Run();
    }
  }

  private static World CreateWorld(WorkerPool? workers) {
    var builder = new RuntimeBuilder().AddModule<TransformModule>();
    return (workers is null ? builder : builder.UseWorkers(workers)).Build().CreateWorld();
  }

  private static Entity[] Populate(World world, int size, Reference reference) {
    var root = world.Blueprint().Add<LocalTransform>().Add<WorldTransform>().Prepare();
    var child = world.Blueprint().Add<LocalTransform>().Add<WorldTransform>().Add<Parent>().Prepare();
    var entities = new Entity[size];
    for (var index = 0; index < size; index++) entities[index] = (reference.Parents[index] < 0 ? root : child).Create();
    using var write = world.Write();
    for (var index = 0; index < size; index++) {
      write.Set(entities[index], reference.Locals[index]);
      if (reference.Parents[index] >= 0) {
        write.Set(entities[index], new Parent { Value = entities[reference.Parents[index]] });
      }
    }

    return entities;
  }

  private static long CountDifferences(World world, Entity[] entities, Reference reference) {
    var differences = 0L;
    using var read = world.Read();
    for (var index = 0; index < entities.Length; index++)
      if (read.Get<WorldTransform>(entities[index]).Value != reference.Worlds[index]) {
        differences++;
      }

    return differences;
  }

  /// <summary>
  ///   The same transforms in arrays, where a parent always comes before its children. The positions are small integers, so
  ///   that both sides give the same numbers however they round.
  /// </summary>
  private sealed class Reference {
    internal readonly LocalTransform[] Locals;
    internal readonly int[] Parents;
    internal readonly Matrix4x4[] Worlds;

    internal Reference(int size, Func<int, int> parentOf) {
      Locals = new LocalTransform[size];
      Parents = new int[size];
      Worlds = new Matrix4x4[size];
      for (var index = 0; index < size; index++) {
        Locals[index] = LocalTransform.Identity with { Position = new Vector3(index % 3, 0, 1) };
        Parents[index] = parentOf(index);
      }
    }

    internal void Compute() {
      for (var index = 0; index < Locals.Length; index++) {
        var matrix = Locals[index].ToMatrix();
        Worlds[index] = Parents[index] < 0 ? matrix : matrix * Worlds[Parents[index]];
      }
    }
  }
}

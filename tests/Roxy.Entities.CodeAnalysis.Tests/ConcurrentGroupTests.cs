// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Numerics;
using Roxy.Entities.CodeAnalysis.Tests.Fixtures;
using Roxy.Entities.CodeAnalysis.Tests.Harness;
using static Roxy.Entities.CodeAnalysis.Tests.Fixtures.ConcurrentGroupSystems;
using static Roxy.Entities.CodeAnalysis.Tests.Fixtures.ParallelSystems;

namespace Roxy.Entities.CodeAnalysis.Tests;

/// <summary>
///   Exercises generated systems in a concurrent group: the access they declare comes from their signature, and
///   the group ends as it ends when it runs in sequence.
/// </summary>
public sealed class ConcurrentGroupTests {
  private const int WORKERS = 3;
  private const int MANY = 6000;

  private const string PREAMBLE = """
    using Roxy.Entities;
    [Component] public struct Position : IComponent { public float X; }
    [Component] public struct Velocity : IComponent { public float X; }
    [Component] public struct Shield : IEnableableComponent { public int Value; }
    [Component] public struct Mark : IComponent { public int Value; }
    [Tag] public struct Player : IComponent;
    public struct Step { public float Value; }
    public struct Gravity { public float Value; }
    public struct Wind { public float Value; }

    """;

  public static TheoryData<int> Modes => [WORKERS, 0, -1];

  [Fact]
  public void Every_kind_of_parameter_declares_its_access() {
    var text = Generated("""
      [System] [WithAll<Player>] [WithChanged<Mark>]
      public readonly partial struct S : ISystem {
        public void Execute(Entity entity, ref Position p, in Velocity v, OptionalRead<Shield> shield,
          OptionalWrite<Mark> mark, [Resource] in Gravity gravity, [Resource] ref Wind wind, CommandBuffer commands) { }
      }
      """, "S");

    Assert.Contains(
      "static void global::Roxy.Entities.ISchedulable<S>.DeclareAccess(global::Roxy.Entities.ScheduleAccess access)",
      text, StringComparison.Ordinal);
    foreach (var call in (string[]) [
               "access.Write<global::Position>();", "access.Read<global::Velocity>();",
               "access.Read<global::Shield>();", "access.Write<global::Mark>();",
               "access.ReadResource<global::Gravity>();", "access.WriteResource<global::Wind>();"
             ])
      Assert.Contains(call, text, StringComparison.Ordinal);

    // Neither the entity, nor the buffer, nor a filter on membership declares anything.
    Assert.DoesNotContain("Player>();", text, StringComparison.Ordinal);
    Assert.DoesNotContain("Entity>();", text, StringComparison.Ordinal);
  }

  [Fact]
  public void A_change_filter_on_a_component_that_is_no_column_declares_a_read() {
    var text = Generated("""
      [System] [WithChanged<Mark>]
      public readonly partial struct S : ISystem { public void Execute(ref Position p) { } }
      """, "S");
    Assert.Contains("access.Read<global::Mark>();", text, StringComparison.Ordinal);
  }

  [Fact]
  public void A_system_that_touches_no_data_declares_an_empty_access() {
    var text = Generated("""
      [System] [WithAll<Position>]
      public readonly partial struct S : ISystem { public void Execute(Entity entity, CommandBuffer commands) { } }
      """, "S");
    Assert.Contains("ISchedulable<S>.DeclareAccess", text, StringComparison.Ordinal);
    Assert.DoesNotContain("access.", text, StringComparison.Ordinal);
  }

  [Fact]
  public void A_system_that_cannot_be_scheduled_declares_nothing() {
    var text = Generated("""
      [System]
      public readonly partial struct S : ISystem { public void Execute(ref Position p, [Input] in Step step) { } }
      """, "S");
    Assert.DoesNotContain("DeclareAccess", text, StringComparison.Ordinal);
  }

  [Fact]
  public void A_resource_only_read_through_a_write_scope_is_borrowed_for_reading() {
    var text = Generated("""
      [System]
      public readonly partial struct S : ISystem {
        public void Execute(ref Position p, [Resource] in Gravity gravity, [Resource] ref Wind wind) { }
      }
      [System] [Parallel]
      public readonly partial struct P : ISystem {
        public void Execute(ref Position p, [Resource] in Gravity gravity) { }
      }
      [System]
      public readonly partial struct R : ISystem {
        public void Execute(in Position p, [Resource] in Gravity gravity) { }
      }
      """, "S", "P", "R");
    Assert.Contains("__scope.ReadResource<global::Gravity>()", text, StringComparison.Ordinal);
    Assert.Contains("__scope.Resource<global::Wind>()", text, StringComparison.Ordinal);
  }

  [Theory]
  [MemberData(nameof(Modes))]
  public void A_concurrent_group_of_generated_systems_ends_as_the_same_group_in_sequence(int workers) {
    for (var round = 0; round < 10; round++) {
      using var pool = workers < 0 ? null : new WorkerPool(workers);
      Assert.Equal(RunOnce(pool, false), RunOnce(pool, true));
    }
  }

  private static List<(int Health, float X, float Speed)> RunOnce(WorkerPool? pool, bool concurrent) {
    var builder = new RuntimeBuilder().AddModule<TestModule>();
    using var world = (pool is null ? builder : builder.UseWorkers(pool)).Build().CreateWorld();
    world.SetResource(new Boost { Value = 2 });
    for (var index = 0; index < MANY; index++) {
      var entity = world.Create();
      world.Add(entity, new Health(index));
      world.Add(entity, new Position(new Vector3(index, 0, 0)));
      world.Add(entity, new Velocity(Vector3.One));
      if (index % 4 == 0) {
        world.Add(entity, new Stunned(index % 7));
      }
    }

    // Shift, Bloom and Echo share a batch; Speed reads nothing they write but writes what Shift reads.
    using var schedule = world.Schedule()
      .Group("Simulation", group =>
      {
        if (concurrent) {
          group.RunConcurrently();
        }

        group.Add<ShiftSystem>().Add<BloomSystem>().Add<EchoSystem>().Add<SpeedSystem>();
      })
      .Build();
    schedule.Run();
    schedule.Run();

    var values = new List<(int Health, float X, float Speed)>();
    var query = world.Query().Read<Health>().OptionalRead<Position>().OptionalRead<Velocity>().Prepare();
    using var scope = query.Read();
    foreach (var chunk in scope) {
      var health = chunk.Read<Health>();
      var hasPosition = chunk.TryRead<Position>(out var positions);
      var hasVelocity = chunk.TryRead<Velocity>(out var velocities);
      for (var row = 0; row < health.Length; row++)
        values.Add((health[row].Value, hasPosition ? positions[row].Value.X : float.NaN,
          hasVelocity ? velocities[row].Value.X : float.NaN));
    }

    return values;
  }

  private static string Generated(string source, params string[] systems) {
    var (output, result) = GeneratorHarness.RunGenerator(GeneratorHarness.Compile(PREAMBLE + source));
    Assert.Empty(GeneratorHarness.Errors(output));
    return string.Join("\n", result.GeneratedTrees
      .Where(tree => systems.Any(system
        => Path.GetFileName(tree.FilePath).StartsWith(system + ".", StringComparison.Ordinal)))
      .Select(static tree => tree.ToString()));
  }
}

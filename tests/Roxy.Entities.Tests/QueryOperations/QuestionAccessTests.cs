// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using static Roxy.Entities.Tests.Fixtures.EnableableComponents;

namespace Roxy.Entities.Tests.QueryOperations;

/// <summary>Which accesses a question can be asked next to.</summary>
[SuppressMessage("ReSharper", "AccessToDisposedClosure",
  Justification = "Assert.Throws invokes its delegate before anything it captures is disposed.")]
public sealed class QuestionAccessTests {
  private const int SLOTS = 8;

  [Fact]
  public void Questions_are_asked_next_to_reads() {
    using var fixture = Create();
    var world = fixture.World;
    var reading = world.Query().Read<Health>().Prepare();
    var writing = world.Query().Write<Health>().WriteLookup<Position>().Prepare();
    using (world.Read())
    using (reading.Read()) {
      AssertAnswers(reading);
      // It hands out no component, so a query that writes can be asked too.
      AssertAnswers(writing);
    }

    // Nothing stays held.
    world.Create();
    Assert.Throws<InvalidOperationException>(() => writing.Read().Dispose());
  }

  [Fact]
  public void Questions_are_refused_while_the_world_is_written_or_changed() {
    using var fixture = Create();
    var world = fixture.World;
    var query = world.Query().Read<Health>().Prepare();
    var writing = world.Query().Write<Position>().Prepare();
    var blueprint = world.Blueprint().Add<Health>().Prepare();
    using (world.Write()) {
      AssertRefused(query);
    }

    using (writing.Write()) {
      AssertRefused(query);
    }

    using (blueprint.CreateMany(2)) {
      AssertRefused(query);
    }

    Assert.Equal(3, query.Count());
  }

  [Fact]
  public void While_systems_run_together_only_a_writer_of_a_filtered_component_conflicts() {
    using var fixture = Create();
    var world = fixture.World;
    var writer = world.Query().Write<Health>().Prepare();
    var positions = world.Query().Write<Position>().Prepare();
    var reading = world.Query().Read<Health>().Prepare();
    var writing = world.Query().Write<Health>().All<Stunned>().None<Player>().Prepare();
    var watching = world.Query().Changed<Health>().Prepare();
    using (world.OpenBatch(SLOTS)) {
      using (writer.Write()) {
        // Neither reads what is written: they count rows.
        AssertAnswers(reading);
        AssertAnswers(writing);
        // This one reads the versions of the component.
        AssertRefused(watching);
      }

      using (positions.Write())
      using (reading.Read()) {
        AssertAnswers(watching);
        AssertAnswers(writing);
      }

      using (world.Read()) {
        AssertAnswers(writing);
      }

      using (world.Write()) {
        AssertRefused(reading);
      }

      // Asking holds nothing afterwards, so whoever writes comes in.
      using (writer.Write()) {
      }
    }

    world.Create();
  }

  [Fact]
  public void Questions_fail_after_the_world_is_disposed() {
    PreparedQuery query;
    using (var fixture = Create()) {
      query = fixture.World.Query().Read<Health>().Prepare();
    }

    Assert.Throws<ObjectDisposedException>(() => query.Count());
    Assert.Throws<ObjectDisposedException>(() => query.IsEmpty());
    Assert.Throws<ObjectDisposedException>(() => query.Single());
  }

  // One entity that every query of these tests selects.
  private static OperationWorld Create() {
    var fixture = new OperationWorld();
    fixture.Fill(1, static (world, entity, _) =>
    {
      world.Add(entity, new Health(1));
      world.Add(entity, new Position(Vector3.One));
      world.Add(entity, new Stunned(1));
    });
    return fixture;
  }

  private static void AssertAnswers(PreparedQuery query) {
    Assert.Equal(1, query.Count());
    Assert.False(query.IsEmpty());
    Assert.NotEqual(default, query.Single());
  }

  private static void AssertRefused(PreparedQuery query) {
    Assert.Contains("conflicts", Assert.Throws<InvalidOperationException>(() => query.Count()).Message,
      StringComparison.Ordinal);
    Assert.Contains("conflicts", Assert.Throws<InvalidOperationException>(() => query.IsEmpty()).Message,
      StringComparison.Ordinal);
    Assert.Contains("conflicts", Assert.Throws<InvalidOperationException>(() => query.Single()).Message,
      StringComparison.Ordinal);
  }
}

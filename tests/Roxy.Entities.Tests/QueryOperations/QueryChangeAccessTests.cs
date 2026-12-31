// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using static Roxy.Entities.Tests.Fixtures.EnableableComponents;
using static Roxy.Entities.Tests.Fixtures.TestBuffers;

namespace Roxy.Entities.Tests.QueryOperations;

/// <summary>What every change through a query refuses before it looks at any entity.</summary>
[SuppressMessage("ReSharper", "AccessToDisposedClosure",
  Justification = "Assert.Throws invokes its delegate before anything it captures is disposed.")]
public sealed class QueryChangeAccessTests {
  public static TheoryData<string> Changes => [.. OperationChange.Names];

  [Theory]
  [MemberData(nameof(Changes))]
  public void Changes_need_exclusive_access(string name) {
    using var fixture = new OperationWorld(100);
    var world = fixture.World;
    var query = OperationChange.Prepare(world, "nothing", name, true);
    var reading = world.Query().Read<Health>().Prepare();
    var writing = world.Query().Write<Health>().Prepare();
    var blueprint = world.Blueprint().Prepare();
    // Someone who has a component disabled is selected for lacking it, and refuses it for having it.
    foreach (var entity in fixture.Entities.Where(world.Exists)) {
      var state = fixture.Capture(entity);
      if (state.Stunned is not null) {
        fixture.SetEnabled<Stunned>(entity, true);
      }

      if (state.Visible) {
        fixture.SetEnabled<Visible>(entity, true);
      }
    }

    var before = fixture.Capture();
    using (world.Read()) {
      AssertRefused();
    }

    using (world.Write()) {
      AssertRefused();
    }

    using (reading.Read()) {
      AssertRefused();
    }

    using (writing.Write()) {
      AssertRefused();
    }

    using (blueprint.CreateMany(1)) {
      AssertRefused();
    }

    using (world.OpenBatch(4)) {
      AssertRefused();
    }

    fixture.AssertCaptured(before);
    // Nothing but the access was in its way.
    OperationChange.Get(name).ByQuery(world, query);
    world.ValidateInvariants();

    void AssertRefused() {
      Assert.Throws<InvalidOperationException>(() => OperationChange.Get(name).ByQuery(world, query));
    }
  }

  [Theory]
  [MemberData(nameof(Changes))]
  public void Changes_need_a_query_of_this_world(string name) {
    using var other = new OperationWorld(10);
    using var fixture = new OperationWorld(10);
    var (own, foreign) = (fixture.World.Query().Prepare(), other.World.Query().Prepare());
    var before = other.Capture();
    Assert.Throws<ArgumentNullException>(() => OperationChange.Get(name).ByQuery(fixture.World, null!));
    Assert.Throws<ArgumentException>(() => OperationChange.Get(name).ByQuery(fixture.World, foreign));
    other.AssertCaptured(before);

    // The access was not kept.
    fixture.World.Create();
    fixture.World.Dispose();
    Assert.Throws<ObjectDisposedException>(() => OperationChange.Get(name).ByQuery(fixture.World, own));
  }

  [Theory]
  [InlineData(0)]
  [InlineData(10)]
  public void The_type_is_checked_even_when_nothing_is_selected(int entities) {
    using var fixture = new OperationWorld();
    var world = fixture.World;
    fixture.Fill(entities, static (_, _, _) => { });
    var query = world.Query().Prepare();
    var archetypes = world.GetStatistics().ArchetypeCount;

    AssertInvalid("Tags have no data storage.", () => world.Add(query, new Player()));
    AssertInvalid("The component is a buffer, not one value; use the members for buffers.",
      () => world.Add(query, new Item(1)));
    const string RESERVED = "Only the runtime adds and removes AwaitingCleanup.";
    AssertInvalid(RESERVED, () => world.Add<AwaitingCleanup>(query));
    AssertInvalid(RESERVED, () => world.Add(query, new AwaitingCleanup()));
    AssertInvalid(RESERVED, () => world.Remove<AwaitingCleanup>(query));
    Assert.ThrowsAny<Exception>(() => world.Add<Velocity>(query));
    Assert.ThrowsAny<Exception>(() => world.Add(query, new Velocity()));
    Assert.ThrowsAny<Exception>(() => world.Remove<Velocity>(query));
    Assert.ThrowsAny<Exception>(() => world.AddBuffer<Outside>(query, []));
    Assert.Equal((entities, archetypes), (query.Count(), world.GetStatistics().ArchetypeCount));
    world.ValidateInvariants();
  }

  [Fact]
  public void The_access_a_query_declares_does_not_matter() {
    using var fixture = new OperationWorld();
    var world = fixture.World;
    fixture.Fill(10, static (world, entity, index) =>
    {
      world.Add(entity, new Health(index));
      world.Add(entity, new Stunned(index));
    });
    var writing = world.Query().Write<Health>().OptionalWrite<Position>().WriteLookup<Stunned>().Prepare();
    world.Add<Player>(writing);
    Assert.Equal(10, world.Query().All<Player>().Prepare().Count());
    world.Destroy(writing);
    Assert.Equal(0u, world.EntityCount);
  }

  private static void AssertInvalid(string message, Action change)
    => Assert.Equal(message, Assert.Throws<InvalidOperationException>(change).Message);
}

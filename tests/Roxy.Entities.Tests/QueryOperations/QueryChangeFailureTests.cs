// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Numerics;
using Roxy.Entities.Diagnostics;
using static Roxy.Entities.Tests.Fixtures.CleanupComponents;
using static Roxy.Entities.Tests.Fixtures.EnableableComponents;
using static Roxy.Entities.Tests.QueryOperations.OperationWorld;

namespace Roxy.Entities.Tests.QueryOperations;

/// <summary>A change that throws leaves the World as it was, and can be repeated.</summary>
public sealed class QueryChangeFailureTests {
  private const int ENTITIES = 600;

  // Each change here has several source archetypes, several destinations, chunks to fill and chunks to allocate.
  private readonly static string[] _changes = [
    "Destroy", "Add tag", "Add Position", "Add outside buffer", "Remove Health", "Remove Body"
  ];

  public static TheoryData<string, int, int> Faults {
    get
    {
      var data = new TheoryData<string, int, int>();
      foreach (var change in _changes) {
        foreach (var stage in new[] {
                   PreparationStage.Archetype, PreparationStage.QueryBinding, PreparationStage.QueryPublication,
                   PreparationStage.Transition, PreparationStage.TargetAppend, PreparationStage.ChunkMetadata,
                   PreparationStage.NativePayload, PreparationStage.AfterNativePayload, PreparationStage.SourceRemoval
                 }) {
          foreach (var occurrence in new[] { 1, 2 }) data.Add(change, (int)stage, occurrence);
        }
      }

      return data;
    }
  }

  public static TheoryData<string> Changes => [.. _changes];

  [Theory]
  [MemberData(nameof(Faults))]
  public void A_failure_at_any_stage_changes_nothing(string name, int stage, int occurrence) {
    using var fixture = Create();
    var query = Prepare(fixture.World, name);
    var (states, storage, selected) = (fixture.Capture(), fixture.CaptureStorage(), query.Count());

    fixture.Faults.Arm((PreparationStage)stage, occurrence);
    Assert.Throws<OutOfMemoryException>(() => OperationChange.Get(name).ByQuery(fixture.World, query));
    fixture.Faults.Disarm();

    AssertUnchanged(fixture, query, states, storage, selected);
    AssertRepeats(fixture, query, name);
  }

  [Theory]
  [MemberData(nameof(Changes))]
  public void Running_out_of_native_memory_at_any_allocation_changes_nothing(string name) {
    using var probe = Create();
    var before = probe.Allocator.AllocateCalls;
    OperationChange.Get(name).ByQuery(probe.World, Prepare(probe.World, name));
    var allocations = probe.Allocator.AllocateCalls - before;
    Assert.True(allocations > 2);

    using var fixture = Create();
    var query = Prepare(fixture.World, name);
    var (states, storage, selected) = (fixture.Capture(), fixture.CaptureStorage(), query.Count());
    // Every allocation of a chunk, and some of the blocks of a buffer, which has one per entity.
    for (var allocation = 0; allocation < allocations; allocation += Math.Max(1, allocations / 25)) {
      fixture.Allocator.FailAllocationAfter(allocation);
      Assert.Throws<OutOfMemoryException>(() => OperationChange.Get(name).ByQuery(fixture.World, query));
      fixture.FailedAllocations++;
      AssertUnchanged(fixture, query, states, storage, selected);
    }

    fixture.Allocator.FailAllocationAfter(allocations - 1);
    Assert.Throws<OutOfMemoryException>(() => OperationChange.Get(name).ByQuery(fixture.World, query));
    fixture.FailedAllocations++;
    AssertUnchanged(fixture, query, states, storage, selected);
    AssertRepeats(fixture, query, name);
  }

  [Theory]
  [InlineData("Destroy")]
  [InlineData("Add default Health")]
  [InlineData("Remove Health")]
  public void One_entity_that_awaits_cleanup_refuses_the_change(string name) {
    using var fixture = new OperationWorld();
    var world = fixture.World;
    var entities = fixture.Fill(1000, (target, entity, index) =>
    {
      target.Add(entity, new Body(index));
      if (string.Equals(name, "Remove Health", StringComparison.Ordinal)) {
        target.Add(entity, new Health(index));
      }
    });
    world.Destroy(entities[500]);
    AssertRefused(fixture, world.Query().All<Body>().Prepare(), name,
      "The query selects entities that are not alive, because they await cleanup.");

    OperationChange.Get(name).ByQuery(world, world.Query().All<Body>().None<AwaitingCleanup>().Prepare());
    Assert.True(world.IsAwaitingCleanup(entities[500]));
    world.ValidateInvariants();
  }

  [Theory]
  [InlineData("Add default Health", "The query selects entities that already have 'Health'.")]
  [InlineData("Remove tag", "The query selects entities that lack 'Player'.")]
  [InlineData("Remove Body", "The query selects entities that lack 'Body'.")]
  public void One_entity_with_other_components_refuses_the_change(string name, string message) {
    using var fixture = new OperationWorld();
    // The last archetype is the one that does not allow it.
    fixture.Fill(1000, (world, entity, index) =>
    {
      world.Add(entity, new Position(new Vector3(index)));
      if (string.Equals(name, "Remove tag", StringComparison.Ordinal) &&
          index != 999) {
        world.Add<Player>(entity);
      }

      if (string.Equals(name, "Remove Body", StringComparison.Ordinal) &&
          index != 999) {
        world.Add(entity, new Body(index));
      }

      if (string.Equals(name, "Add default Health", StringComparison.Ordinal) &&
          index == 999) {
        world.Add(entity, new Health(index));
      }
    });
    AssertRefused(fixture, fixture.World.Query().All<Position>().Prepare(), name, message);
  }

  [Fact]
  public void An_archetype_without_selected_rows_refuses_nothing() {
    using var fixture = new OperationWorld();
    var world = fixture.World;
    var entities = fixture.Fill(40, static (world, entity, index) =>
    {
      world.Add(entity, new Stunned(index));
      if (index % 2 == 0) {
        world.Add<Player>(entity);
      }
    });
    for (var index = 0; index < entities.Length; index += 2) fixture.SetEnabled<Stunned>(entities[index], false);
    world.Add<Player>(world.Query().All<Stunned>().Prepare());
    Assert.Equal(40, world.Query().All<Player>().Prepare().Count());
    world.ValidateInvariants();
  }

  [Fact]
  public void A_set_that_does_not_fit_in_a_chunk_changes_nothing() {
    using var fixture = Create();
    var query = fixture.World.Query().All<Health>().None<AwaitingCleanup>().Prepare();
    var (states, storage, selected) = (fixture.Capture(), fixture.CaptureStorage(), query.Count());
    Assert.Throws<InvalidOperationException>(() => fixture.World.Add<Oversized>(query));
    AssertUnchanged(fixture, query, states, storage, selected);
  }

  private static void AssertRefused(OperationWorld fixture, PreparedQuery query, string name, string message) {
    var (states, storage, selected) = (fixture.Capture(), fixture.CaptureStorage(), query.Count());
    var archetypes = fixture.World.GetStatistics().ArchetypeCount;
    Assert.Equal(message,
      Assert.Throws<InvalidOperationException>(() => OperationChange.Get(name).ByQuery(fixture.World, query)).Message);
    AssertUnchanged(fixture, query, states, storage, selected);
    // It is refused before anything is prepared.
    Assert.Equal(archetypes, fixture.World.GetStatistics().ArchetypeCount);
  }

  private static void AssertUnchanged(OperationWorld fixture, PreparedQuery query, State[] states, string storage,
    int selected) {
    fixture.World.ValidateInvariants();
    fixture.AssertCaptured(states);
    Assert.Equal(storage, fixture.CaptureStorage());
    // Its memory of change filters did not move either.
    Assert.Equal(selected, query.Count());
  }

  private static void AssertRepeats(OperationWorld fixture, PreparedQuery query, string name) {
    using var expected = Create();
    Assert.True(OperationChange.Get(name).TryApply(expected.World, Traverse(Prepare(expected.World, name))));
    OperationChange.Get(name).ByQuery(fixture.World, query);
    fixture.World.ValidateInvariants();
    fixture.AssertCaptured(expected.Capture());
  }

  // The filter on Stunned gives the query a memory to keep, and leaves some rows of every chunk where they are.
  private static PreparedQuery Prepare(World world, string name)
    => OperationChange.Get(name).Guard(world.Query().Changed<Stunned>()).Prepare();

  // Four archetypes that no change of these tests has seen, with chunks that are full and chunks that are not.
  private static OperationWorld Create() {
    var fixture = new OperationWorld();
    // Between them they match every new archetype, which is bound to them before anything moves.
    fixture.World.Query().Prepare();
    fixture.World.Query().All<AwaitingCleanup>().Prepare();
    var entities = fixture.Fill(ENTITIES, static (world, entity, index) =>
    {
      world.Add(entity, new Stunned(index));
      world.Add(entity, new Health(index));
      world.Add(entity, new Body(index));
      if (index % 2 == 0) {
        world.AddBuffer(entity, Voices(index % 5));
      }

      if (index % 3 == 0) {
        world.Add(entity, new Sound(index));
      }
    });
    for (var index = 0; index < entities.Length; index += 7) fixture.SetEnabled<Stunned>(entities[index], false);
    return fixture;
  }
}

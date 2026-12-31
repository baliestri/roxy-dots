// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using Roxy.Entities.Diagnostics;
using Roxy.Entities.Serialization;
using static Roxy.Entities.Tests.Fixtures.CleanupComponents;
using static Roxy.Entities.Tests.Fixtures.CloneComponents;
using static Roxy.Entities.Tests.Fixtures.ReferenceComponents;
using static Roxy.Entities.Tests.Fixtures.TestBuffers;

namespace Roxy.Entities.Tests.Cloning;

/// <summary>A clone that fails leaves the World as it was, and can be repeated.</summary>
public sealed class CloneFailureTests {
  /// <summary>How a clone starts, and how many groups it creates.</summary>
  public enum Way {
    One,
    Many,
    Recorded
  }

  private const int MANY = 1100;

  public static TheoryData<Way, int, int> Faults {
    get
    {
      var data = new TheoryData<Way, int, int>();
      foreach (var way in Enum.GetValues<Way>()) {
        foreach (var stage in new[] {
                   PreparationStage.Archetype, PreparationStage.QueryBinding, PreparationStage.QueryPublication,
                   PreparationStage.Transition, PreparationStage.TargetAppend, PreparationStage.ChunkMetadata,
                   PreparationStage.NativePayload, PreparationStage.AfterNativePayload
                 }) {
          foreach (var occurrence in new[] { 1, 2 }) data.Add(way, (int)stage, occurrence);
        }

        if (way == Way.Many) {
          data.Add(way, (int)PreparationStage.EntityPage, 1);
        }
      }

      return data;
    }
  }

  public static TheoryData<Way> Ways => [.. Enum.GetValues<Way>()];

  [Theory]
  [MemberData(nameof(Faults))]
  public void A_failure_at_any_stage_changes_nothing(Way way, int stage, int occurrence) {
    using var fixture = CreateGroup(out var members);
    var storage = fixture.DescribeStorage(members);

    fixture.Faults.Arm((PreparationStage)stage, occurrence);
    AssertFails<OutOfMemoryException>(fixture, members[0], way, PlaybackError.ResourceExhausted);
    fixture.Faults.Disarm();

    fixture.World.ValidateInvariants();
    Assert.Equal(storage, fixture.DescribeStorage(members));
    AssertRepeats(fixture, members[0], way);
  }

  [Theory]
  [MemberData(nameof(Ways))]
  public void Running_out_of_native_memory_at_any_allocation_changes_nothing(Way way) {
    using var probe = CreateGroup(out var probed);
    var before = probe.Allocator.AllocateCalls;
    Clone(probe, probed[0], way);
    var allocations = probe.Allocator.AllocateCalls - before;
    Assert.True(allocations > 4);

    using var fixture = CreateGroup(out var members);
    var storage = fixture.DescribeStorage(members);
    for (var allocation = 0; allocation < allocations; allocation += Math.Max(1, allocations / 40)) {
      fixture.Allocator.FailAllocationAfter(allocation);
      AssertFails<OutOfMemoryException>(fixture, members[0], way, PlaybackError.ResourceExhausted);
      fixture.FailedAllocations++;
      fixture.World.ValidateInvariants();
      Assert.Equal(storage, fixture.DescribeStorage(members));
    }

    AssertRepeats(fixture, members[0], way);
  }

  [Theory]
  [MemberData(nameof(Ways))]
  [SuppressMessage("ReSharper", "AccessToModifiedClosure",
    Justification = "The mapper has to see what the test changes.")]
  public void A_mapper_that_throws_leaves_no_entity_behind(Way way) {
    // A mapper of the group runs twice to find it. What comes after are the references of the copies.
    var calls = 0;
    var failing = 0;
    var runtime = CreateCloneBuilder().MapEntityReferences((ref Tank _, EntityReferenceMap _) =>
    {
      if (++calls == failing) {
        throw new NotSupportedException();
      }
    }).Build();
    using var fixture = CreateGroup(out var members, runtime);
    var storage = fixture.DescribeStorage(members);
    for (failing = 1; failing <= (way == Way.Many ? 5 : 4); failing++) {
      calls = 0;
      AssertFails<NotSupportedException>(fixture, members[0], way, PlaybackError.Unexpected);
      Assert.Equal(failing, calls);
      fixture.World.ValidateInvariants();
      Assert.Equal(storage, fixture.DescribeStorage(members));
    }

    failing = 0;
    AssertRepeats(fixture, members[0], way);
  }

  [Fact]
  [SuppressMessage("ReSharper", "AccessToDisposedClosure",
    Justification = "The mapper runs before the World is disposed.")]
  [SuppressMessage("ReSharper", "AccessToModifiedClosure",
    Justification = "The mapper has to see what the test changes.")]
  public void A_mapper_cannot_use_the_World_while_it_runs() {
    World? used = null;
    var runtime = CreateCloneBuilder().MapEntityReferences((ref Pair _, EntityReferenceMap _) => used?.Create())
      .Build();
    using var fixture = new CloneWorld(runtime);
    var source = fixture.Create(static (world, entity) => world.Add(entity, new Pair(entity, 1, default)));
    used = fixture.World;
    Assert.Throws<InvalidOperationException>(() => fixture.World.Clone(source));
    Assert.Equal(1u, fixture.World.EntityCount);
    used = null;
    Assert.Equal(new Pair(source, 1, default), fixture.Get<Pair>(source));
    var copy = fixture.World.Clone(source);
    Assert.Equal(new Pair(copy, 1, default), fixture.Get<Pair>(copy));
  }

  [Fact]
  [SuppressMessage("ReSharper", "AccessToModifiedClosure",
    Justification = "The mapper has to see what the test changes.")]
  public void The_handles_of_a_failed_clone_never_become_valid() {
    var kept = new List<Entity>();
    var fails = true;
    var runtime = CreateCloneBuilder().MapEntityReferences((ref Pair pair, EntityReferenceMap _) =>
    {
      kept.Add(pair.First);
      if (fails) {
        throw new NotSupportedException();
      }
    }).Build();
    using var fixture = new CloneWorld(runtime);
    var source = fixture.Create(static (world, entity) => world.Add(entity, new Pair(entity, 1, default)));
    Assert.Throws<NotSupportedException>(() => fixture.World.Clone(source));
    var leaked = Assert.Single(kept);
    Assert.False(fixture.World.Exists(leaked));
    fails = false;
    var copy = fixture.World.Clone(source);
    Assert.NotEqual(leaked, copy);
    Assert.Equal(leaked.Index, copy.Index);
    Assert.False(fixture.World.Exists(leaked));
  }

  // A tank with a turret and wheels in several archetypes, with cleanup components, and with buffers outside the chunks.
  private static CloneWorld CreateGroup(out Entity[] members, Runtime? runtime = null) {
    var fixture = new CloneWorld(runtime);
    var world = fixture.World;
    // Matches every archetype, so each new one is bound to it.
    world.Query().Prepare();
    var turret = fixture.Create(static (target, entity) => target.Add(entity, new Tank(default, 2)),
      static (target, entity) => target.Add(entity, new Body(2)),
      static (target, entity) => target.AddBuffer(entity, Items(9)));
    var left = fixture.Create(static (target, entity) => target.Add(entity, new Health(3)),
      static (target, entity) => target.Add(entity, new Body(3)));
    var right = fixture.CreateFull(4);
    var tank = fixture.Create(static (target, entity) => target.Add(entity, new Health(1)),
      static (target, entity) => target.Add(entity, new Body(1)),
      static (target, entity) => target.AddBuffer(entity, Items(30)));
    world.Add(tank, new Tank(turret, 1));
    world.AddBuffer(tank, [new Wheel(left), new Wheel(right), new Wheel(tank)]);
    members = [tank, turret, left, right];
    return fixture;
  }

  private static void AssertFails<TException>(CloneWorld fixture, Entity source, Way way, PlaybackError error)
    where TException : Exception {
    if (way != Way.Recorded) {
      Assert.Throws<TException>(() => Clone(fixture, source, way));
      return;
    }

    using var commands = fixture.World.CreateCommandBuffer();
    var copy = commands.Clone(source);
    if (error == PlaybackError.Unexpected) {
      Assert.Throws<TException>(() => commands.Playback());
    }
    else {
      commands.Playback();
    }

    Assert.Equal(new PlaybackResult(0, 0, error), commands.LastResult);
    Assert.False(commands.TryResolve(copy, out var _));
  }

  private static void AssertRepeats(CloneWorld fixture, Entity source, Way way) {
    var copy = Clone(fixture, source, way);
    var copies = way == Way.Many ? MANY : 1;
    Assert.Equal((uint)(4 * (copies + 1)), fixture.World.EntityCount);
    Assert.Equal(new Wheel(copy), fixture.GetBuffer<Wheel>(copy)[2]);
    Assert.Equal(Items(30), fixture.GetBuffer<Item>(copy));
    Assert.Equal(Items(9), fixture.GetBuffer<Item>(fixture.Get<Tank>(copy).Turret));
  }

  private static Entity Clone(CloneWorld fixture, Entity source, Way way) {
    switch (way) {
      case Way.One:
        return fixture.World.Clone(source);
      case Way.Many:
        using (var scope = fixture.World.CloneMany(source, MANY)) {
          foreach (var chunk in scope) return chunk.Entities[0];
        }

        throw new InvalidOperationException("Nothing was created.");
      default:
        using (var commands = fixture.World.CreateCommandBuffer()) {
          var copy = commands.Clone(source);
          commands.Playback();
          return commands.Resolve(copy);
        }
    }
  }
}

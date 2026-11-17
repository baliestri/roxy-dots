// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Roxy.Entities.Diagnostics;
using Roxy.Entities.Queries;
using Roxy.Entities.Tests.Fixtures;

namespace Roxy.Entities.Tests.Correctness;

public sealed class QueryCommandFailureTests {
  [Fact]
  public void Retained_empty_archetype_is_already_known_by_queries_after_failure() {
    var faults = new PreparationFaults();
    var allocator = new TrackingNativeAllocator();
    try {
      using var world = CreateRuntime().CreateWorld(allocator, faults);
      var query = world.Query().Read<Health>().Prepare();
      var entity = world.Create();
      faults.Arm(PreparationStage.Transition);
      Assert.Throws<OutOfMemoryException>(() => world.Add(entity, new Health(5)));
      faults.Disarm();
      world.ValidateInvariants();
      world.Add(entity, new Health(5));
      var seen = 0;
      using (var scope = query.Read()) {
        foreach (var chunk in scope) seen += chunk.Count;
      }

      Assert.Equal(1, seen);
    }
    finally {
      Assert.Equal(0, allocator.ActiveBlocks);
    }
  }

  [Fact]
  public void World_invariants_reject_duplicate_query_bindings() {
    var runtime = CreateRuntime();
    using var world = runtime.CreateWorld();
    var entity = world.Create();
    world.Add(entity, new Health(5));
    var health = runtime.Components.Resolve<Health>().Id;
    var definition = QueryDefinition.Create(runtime.Components, [health], [], false, [], []);
    var plan = world.PrepareQuery(definition);
    var binding = Assert.Single(plan.Bindings);
    plan.EnsureBindingCapacity(2);
    plan.PublishBinding(binding);
    Assert.Throws<InvalidOperationException>(world.ValidateInvariants);
  }

  [Theory]
  [InlineData((int)PreparationStage.QueryPlan, 1)]
  [InlineData((int)PreparationStage.QueryBinding, 1)]
  [InlineData((int)PreparationStage.QueryBinding, 2)]
  [InlineData((int)PreparationStage.QueryPublication, 1)]
  [SuppressMessage("ReSharper", "DisposeOnUsingVariable",
    Justification = "Native release counters are checked after explicit disposal; using keeps cleanup on failure.")]
  public void Query_preparation_failure_publishes_nothing_and_allows_retry(int stageValue, int occurrence) {
    var faults = new PreparationFaults();
    var allocator = new TrackingNativeAllocator();
    using var world = CreateRuntime().CreateWorld(allocator, faults);
    var plain = world.Create();
    world.Add(plain, new Health(1));
    var tagged = world.Create();
    world.Add(tagged, new Health(2));
    world.Add<Player>(tagged);
    var before = world.GetStatistics();
    // Two archetypes match, so preparation reaches the second binding.
    faults.Arm((PreparationStage)stageValue, occurrence);
    Assert.Throws<OutOfMemoryException>(() => world.Query().All<Health>().Prepare());
    faults.Disarm();
    // Nothing is published, but capacity reserved before the failure stays observable as growth.
    var after = world.GetStatistics();
    Assert.Equal(before with { QueryGrowthEvents = after.QueryGrowthEvents }, after);
    Assert.True(after.QueryGrowthEvents >= before.QueryGrowthEvents);
    Assert.Equal(0, after.QueryPlanCount);
    Assert.Equal(0, after.QueryBindingCount);
    world.ValidateInvariants();
    var query = world.Query().Read<Health>().Prepare();
    Assert.Equal(3, SumHealth(query));
    world.ValidateInvariants();
    world.Dispose();
    AssertReleasedOnce(allocator);
  }

  [Theory]
  [InlineData((int)PreparationStage.Archetype)]
  [InlineData((int)PreparationStage.QueryPublication)]
  [InlineData((int)PreparationStage.QueryBinding)]
  [InlineData((int)PreparationStage.Transition)]
  [InlineData((int)PreparationStage.TargetAppend)]
  [InlineData((int)PreparationStage.ChunkMetadata)]
  [InlineData((int)PreparationStage.NativePayload)]
  [InlineData((int)PreparationStage.AfterNativePayload)]
  [InlineData((int)PreparationStage.SourceRemoval)]
  [SuppressMessage("ReSharper", "DisposeOnUsingVariable",
    Justification = "Native release counters are checked after explicit disposal; using keeps cleanup on failure.")]
  public void Playback_failure_keeps_the_exact_prefix_and_leaves_the_suffix_untouched(int stageValue) {
    var faults = new PreparationFaults();
    var allocator = new TrackingNativeAllocator();
    using var world = CreateRuntime().CreateWorld(allocator, faults);
    var first = world.Create();
    var moving = world.Create();
    var last = world.Create();
    foreach (var entity in new[] { first, moving, last }) world.Add(entity, new Health(10));
    // This query matches the archetype the second command creates, so its binding preparation is reached.
    var withVelocity = world.Query().Read<Velocity>().Prepare();
    using var commands = world.CreateCommandBuffer();
    commands.Set(first, new Health(11));
    commands.Add(moving, new Velocity(new Vector3(1, 2, 3)));
    commands.Set(last, new Health(12));
    var location = world.RequireLocation(moving);
    faults.Arm((PreparationStage)stageValue);
    var result = commands.Playback();
    faults.Disarm();
    Assert.Equal(new PlaybackResult(1, 1, PlaybackError.ResourceExhausted), result);
    Assert.Equal(location, world.RequireLocation(moving));
    Assert.Equal(world.GetStatistics().ChunkCount, allocator.ActiveBlocks);
    using (var read = world.Read()) {
      Assert.Equal(11, read.Get<Health>(first).Value);
      Assert.Equal(10, read.Get<Health>(moving).Value);
      Assert.False(read.Has<Velocity>(moving));
      Assert.Equal(10, read.Get<Health>(last).Value);
    }

    world.ValidateInvariants();
    commands.Reset();
    commands.Add(moving, new Velocity(new Vector3(1, 2, 3)));
    commands.Set(last, new Health(12));
    Assert.True(commands.Playback().Succeeded);
    using (var read = world.Read()) {
      Assert.Equal(new Vector3(1, 2, 3), read.Get<Velocity>(moving).Value);
      Assert.Equal(12, read.Get<Health>(last).Value);
    }

    Assert.Equal(1, CountEntities(withVelocity));
    world.ValidateInvariants();
    commands.Dispose();
    world.Dispose();
    AssertReleasedOnce(allocator);
  }

  [Theory]
  [InlineData((int)PreparationStage.CommandRecords)]
  [InlineData((int)PreparationStage.CommandPayload)]
  public void Recording_failure_keeps_earlier_commands_playable(int stageValue) {
    var faults = new PreparationFaults();
    using var world = CreateRuntime().CreateWorld(new TrackingNativeAllocator(), faults);
    var entities = new Entity[8];
    for (var index = 0; index < entities.Length; index++) {
      entities[index] = world.Create();
      world.Add(entities[index], new Health(0));
    }

    using var commands = world.CreateCommandBuffer(8, 32);
    for (var index = 0; index < entities.Length; index++) commands.Set(entities[index], new Health(index + 1));
    // The ninth Set needs both arrays to grow, so either failpoint is reached and nothing is published.
    faults.Arm((PreparationStage)stageValue);
    Assert.Throws<OutOfMemoryException>(() => commands.Set(entities[0], new Health(99)));
    faults.Disarm();
    Assert.Equal(new PlaybackResult(8, -1, PlaybackError.None), commands.Playback());
    using (var read = world.Read()) {
      for (var index = 0; index < entities.Length; index++)
        Assert.Equal(index + 1, read.Get<Health>(entities[index]).Value);
    }

    Assert.Equal(8u, world.EntityCount);
    world.ValidateInvariants();
  }

  private static int SumHealth(PreparedQuery query) {
    var sum = 0;
    using var scope = query.Read();
    foreach (var chunk in scope) {
      foreach (var value in chunk.Read<Health>()) sum += value.Value;
    }

    return sum;
  }

  private static int CountEntities(PreparedQuery query) {
    var count = 0;
    using var scope = query.Read();
    foreach (var chunk in scope) count += chunk.Count;
    return count;
  }

  private static void AssertReleasedOnce(TrackingNativeAllocator allocator) {
    Assert.Equal(0, allocator.ActiveBlocks);
    Assert.Equal(allocator.AllocateCalls, allocator.FreeCalls);
  }
}

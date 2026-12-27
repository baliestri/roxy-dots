// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Numerics;
using System.Runtime.CompilerServices;
using Roxy.Entities.Commands;
using Roxy.Entities.Diagnostics;
using Roxy.Entities.Tests.Fixtures;
using static Roxy.Entities.Tests.Fixtures.EnableableComponents;

namespace Roxy.Entities.Tests.Commands;

/// <summary>
///   Exercises playback that places a created entity directly in its final archetype when the components it gets are
///   recorded right after its creation.
/// </summary>
public sealed class GroupedCreationTests {
  private const int SPAWNS = 64;

  /// <summary>Every preparation a creation with its components goes through when they are applied in one step.</summary>
  public static TheoryData<int> Stages
    => [
      (int)PreparationStage.EntityPage,
      (int)PreparationStage.Archetype,
      (int)PreparationStage.ChunkMetadata,
      (int)PreparationStage.NativePayload,
      (int)PreparationStage.AfterNativePayload,
      (int)PreparationStage.TargetAppend,
      (int)PreparationStage.QueryBinding,
      (int)PreparationStage.QueryPublication,
      (int)PreparationStage.CreationPlan
    ];

  [Fact]
  public void A_creation_and_its_components_go_straight_to_the_final_archetype() {
    var allocator = new TrackingNativeAllocator();
    using var world = CreateEnableableRuntime().CreateWorld(allocator);
    using var commands = world.CreateCommandBuffer();
    var deferred = commands.Create();
    commands.Add<Player>(deferred);
    commands.Add(deferred, new Velocity(new Vector3(4, 5, 6)));
    commands.Add<Health>(deferred);
    commands.Add(deferred, new Position(new Vector3(1, 2, 3)));
    commands.Add(deferred, new Stunned(7));
    commands.Add<Visible>(deferred);

    Assert.Equal(new PlaybackResult(7, -1, PlaybackError.None), commands.Playback());

    // Only the empty archetype every World starts with and the final one exist, and one chunk was allocated.
    Assert.Equal(2, world.GetStatistics().ArchetypeCount);
    Assert.Equal(1, allocator.AllocateCalls);
    Assert.Equal(7, world.GetStatistics().CommandsExecuted);
    Assert.Equal(7, commands.GetStatistics().TotalApplied);
    var entity = commands.Resolve(deferred);
    using (var read = world.Read()) {
      Assert.Equal(new Vector3(1, 2, 3), read.Get<Position>(entity).Value);
      Assert.Equal(new Vector3(4, 5, 6), read.Get<Velocity>(entity).Value);
      Assert.Equal(0, read.Get<Health>(entity).Value);
      Assert.Equal(7, read.Get<Stunned>(entity).Seconds);
      Assert.True(read.Has<Player>(entity));
      Assert.True(read.IsEnabled<Stunned>(entity));
      Assert.True(read.IsEnabled<Visible>(entity));
    }

    world.ValidateInvariants();
  }

  [Fact]
  public void Nothing_an_earlier_entity_left_in_the_row_survives() {
    using var world = CreateEnableableRuntime().CreateWorld();
    using var commands = world.CreateCommandBuffer();
    var spawned = new DeferredEntity[2];
    for (var index = 0; index < spawned.Length; index++) {
      spawned[index] = commands.Create();
      commands.Add(spawned[index], new Health(9));
      commands.Add(spawned[index], new Stunned(9));
      commands.SetEnabled<Stunned>(spawned[index], false);
    }

    Assert.True(commands.Playback().Succeeded);
    // The first entity keeps the chunk; the row of the second one is used again.
    world.Destroy(commands.Resolve(spawned[1]));
    commands.Reset();
    var again = commands.Create();
    commands.Add<Health>(again);
    commands.Add<Stunned>(again);
    Assert.True(commands.Playback().Succeeded);

    var entity = commands.Resolve(again);
    using var read = world.Read();
    Assert.Equal(0, read.Get<Health>(entity).Value);
    Assert.Equal(0, read.Get<Stunned>(entity).Seconds);
    Assert.True(read.IsEnabled<Stunned>(entity));
  }

  [Fact]
  public void The_order_of_the_components_does_not_change_the_archetype() {
    using var world = CreateRuntime().CreateWorld();
    using var commands = world.CreateCommandBuffer();
    var first = commands.Create();
    commands.Add(first, new Health(1));
    commands.Add(first, new Position(Vector3.One));
    var second = commands.Create();
    commands.Add(second, new Position(Vector3.UnitX));
    commands.Add(second, new Health(2));

    Assert.True(commands.Playback().Succeeded);

    Assert.Equal(2, world.GetStatistics().ArchetypeCount);
    using var read = world.Read();
    Assert.Equal(1, read.Get<Health>(commands.Resolve(first)).Value);
    Assert.Equal(Vector3.One, read.Get<Position>(commands.Resolve(first)).Value);
    Assert.Equal(2, read.Get<Health>(commands.Resolve(second)).Value);
    Assert.Equal(Vector3.UnitX, read.Get<Position>(commands.Resolve(second)).Value);
  }

  [Fact]
  public void A_command_on_another_entity_ends_the_group_and_the_order_is_kept() {
    using var world = CreateRuntime().CreateWorld();
    using var commands = world.CreateCommandBuffer();
    var first = commands.Create();
    commands.Add(first, new Health(1));
    var second = commands.Create();
    commands.Add(second, new Health(2));
    // Recorded after the second creation, so it migrates the first entity instead of joining its group.
    commands.Add(first, new Position(Vector3.One));
    commands.Add(second, new Health(3));
    commands.Add(second, new Position(Vector3.One));

    Assert.Equal(new PlaybackResult(5, 5, PlaybackError.ComponentAlreadyPresent), commands.Playback());

    using var read = world.Read();
    Assert.True(read.Has<Position>(commands.Resolve(first)));
    Assert.Equal(2, read.Get<Health>(commands.Resolve(second)).Value);
    Assert.False(read.Has<Position>(commands.Resolve(second)));
  }

  [Fact]
  public void Playback_leaves_what_the_same_commands_leave_one_at_a_time() {
    var runtime = CreateEnableableRuntime();
    var script = new CommandScript(runtime);
    var random = new Random(20261227);
    for (var round = 0; round < 1000; round++) {
      var steps = script.Generate(random);
      using var grouped = runtime.CreateWorld();
      using var single = runtime.CreateWorld();

      CommandScript.AssertSameOutcome(single, CommandScript.PlayOneAtATime(single, steps), grouped,
        CommandScript.PlayTogether(grouped, steps));
    }
  }

  [Theory]
  [MemberData(nameof(Stages))]
  public void A_group_that_cannot_be_prepared_once_is_applied_one_command_at_a_time(int stageValue) {
    var faults = new PreparationFaults();
    var allocator = new TrackingNativeAllocator();
    using var world = CreateEnableableRuntime().CreateWorld(allocator, faults);
    var query = world.Query().Read<Health>().Prepare();
    using var commands = world.CreateCommandBuffer();
    var deferred = commands.Create();
    commands.Add(deferred, new Health(5));
    commands.Add<Stunned>(deferred);
    faults.Arm((PreparationStage)stageValue);
    var result = commands.Playback();
    faults.Disarm();

    Assert.Equal(new PlaybackResult(3, -1, PlaybackError.None), result);
    Assert.Equal(1u, world.EntityCount);
    Assert.Equal(world.GetStatistics().ChunkCount, allocator.ActiveBlocks);
    using (var scope = query.Read()) {
      foreach (var chunk in scope) Assert.Equal(5, chunk.Read<Health>()[0].Value);
    }

    Assert.True(world.Exists(commands.Resolve(deferred)));
    world.ValidateInvariants();
  }

  [Theory]
  [MemberData(nameof(Stages))]
  public void A_failure_that_persists_is_the_one_the_commands_have_one_at_a_time(int stageValue) {
    var singleFaults = new PreparationFaults();
    var groupedFaults = new PreparationFaults();
    var runtime = CreateEnableableRuntime();
    using var single = runtime.CreateWorld(new TrackingNativeAllocator(), singleFaults);
    var allocator = new TrackingNativeAllocator();
    using var grouped = runtime.CreateWorld(allocator, groupedFaults);
    foreach (var world in new[] { single, grouped }) {
      // An empty entity keeps the chunk of the empty archetype, so some stages are first reached by an Add.
      world.Create();
      world.Query().Read<Health>().Prepare();
    }

    var steps = new CommandScript(runtime).Spawn;
    singleFaults.Arm((PreparationStage)stageValue, persistent: true);
    var expected = CommandScript.PlayOneAtATime(single, steps);
    singleFaults.Disarm();
    groupedFaults.Arm((PreparationStage)stageValue, persistent: true);
    var actual = CommandScript.PlayTogether(grouped, steps);
    groupedFaults.Disarm();

    CommandScript.AssertSameOutcome(single, expected, grouped, actual);
    Assert.Equal(grouped.GetStatistics().ChunkCount, allocator.ActiveBlocks);
  }

  [Fact]
  public void A_set_that_does_not_fit_in_a_chunk_fails_at_the_component_that_does_not_fit() {
    using var world = CreateRuntime().CreateWorld();
    using var commands = world.CreateCommandBuffer();
    var deferred = commands.Create();
    commands.Add(deferred, new Health(5));
    commands.Add<Oversized>(deferred);
    commands.Add<Player>(deferred);

    Assert.Throws<InvalidOperationException>(() => commands.Playback());

    Assert.Equal(new PlaybackResult(2, 2, PlaybackError.Unexpected), commands.LastResult);
    using var read = world.Read();
    Assert.Equal(5, read.Get<Health>(commands.Resolve(deferred)).Value);
    Assert.False(read.Has<Player>(commands.Resolve(deferred)));
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void A_malformed_record_is_reported_at_its_own_position(bool unknownComponent) {
    var runtime = CreateRuntime();
    using var world = runtime.CreateWorld();
    using var commands = world.CreateCommandBuffer();
    var deferred = commands.Create();
    commands.Add(deferred, new Position(Vector3.One));
    var component = unknownComponent ? default : runtime.Components.Resolve<Health>().Id;
    commands.Storage.Append(new CommandRecord(CommandKind.AddValue, default, component, 0, 2) { Deferred = 1 },
      [1, 2]);

    Assert.ThrowsAny<ArgumentException>(() => commands.Playback());

    Assert.Equal(new PlaybackResult(2, 2, PlaybackError.Unexpected), commands.LastResult);
    Assert.Equal(1u, world.EntityCount);
    world.ValidateInvariants();
  }

  [Fact]
  public void Entities_of_an_intermediate_archetype_do_not_look_changed() {
    using var world = CreateRuntime().CreateWorld();
    var bystander = world.Create();
    world.Add(bystander, new Health(1));
    var changed = world.Query().Read<Health>().Changed<Health>().Prepare();
    Assert.Equal([bystander], Collect(changed));
    using var commands = world.CreateCommandBuffer();
    var deferred = commands.Create();
    commands.Add(deferred, new Health(2));
    commands.Add(deferred, new Position(Vector3.One));

    Assert.True(commands.Playback().Succeeded);

    // The new entity is a change; the one whose archetype it would have passed through is not.
    Assert.Equal([commands.Resolve(deferred)], Collect(changed));
  }

  [Fact]
  public void Warm_playback_into_chunks_with_room_allocates_nothing() {
    var allocator = new TrackingNativeAllocator();
    using var world = CreateEnableableRuntime().CreateWorld(allocator);
    using var commands = world.CreateCommandBuffer(SPAWNS * 5, SPAWNS * 2 * Unsafe.SizeOf<Position>());
    var spawned = new DeferredEntity[SPAWNS];
    // One entity stays, so the chunk is never released.
    var anchor = commands.Create();
    AddComponents(commands, anchor);
    Assert.True(commands.Playback().Succeeded);
    for (var iteration = 0; iteration < 8; iteration++) SpawnAndDestroy(world, commands, spawned);
    var native = (allocator.AllocateCalls, allocator.FreeCalls);

    var before = AllocationMeasurement.Start();
    for (var iteration = 0; iteration < 16; iteration++) SpawnAndDestroy(world, commands, spawned);
    var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

    Assert.Equal(0L, allocated);
    Assert.Equal(native, (allocator.AllocateCalls, allocator.FreeCalls));
    Assert.Equal(1u, world.EntityCount);
  }

  private static void SpawnAndDestroy(World world, CommandBuffer commands, DeferredEntity[] spawned) {
    commands.Reset();
    for (var index = 0; index < spawned.Length; index++) {
      spawned[index] = commands.Create();
      AddComponents(commands, spawned[index]);
    }

    if (!commands.Playback().Succeeded) {
      throw new InvalidOperationException("Playback failed.");
    }

    foreach (var deferred in spawned) world.Destroy(commands.Resolve(deferred));
  }

  private static void AddComponents(CommandBuffer commands, DeferredEntity entity) {
    commands.Add<Player>(entity);
    commands.Add(entity, new Position(Vector3.One));
    commands.Add(entity, new Health(3));
    commands.Add<Stunned>(entity);
  }

  private static List<Entity> Collect(PreparedQuery query) {
    var entities = new List<Entity>();
    using var scope = query.Read();
    foreach (var chunk in scope) entities.AddRange(chunk.Entities);
    return entities;
  }
}

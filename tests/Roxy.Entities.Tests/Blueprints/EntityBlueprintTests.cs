// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Buffers;
using System.Numerics;
using Roxy.Entities.Diagnostics;
using Roxy.Entities.Serialization;
using Roxy.Entities.Tests.Fixtures;
using static Roxy.Entities.Tests.Fixtures.EnableableComponents;

namespace Roxy.Entities.Tests.Blueprints;

/// <summary>Exercises describing a set of components and creating entities with it one at a time.</summary>
public sealed class EntityBlueprintTests {
  /// <summary>Every preparation a single creation goes through once its blueprint exists.</summary>
  public static TheoryData<int> Stages
    => [
      (int)PreparationStage.EntityPage,
      (int)PreparationStage.ChunkMetadata,
      (int)PreparationStage.NativePayload,
      (int)PreparationStage.AfterNativePayload,
      (int)PreparationStage.TargetAppend
    ];

  [Fact]
  public void An_entity_starts_with_the_defaults_of_its_blueprint_in_its_final_archetype() {
    var allocator = new TrackingNativeAllocator();
    using var world = CreateEnableableRuntime().CreateWorld(allocator);
    var blueprint = world.Blueprint()
      .Add<Player>()
      .Add(new Position(new Vector3(1, 2, 3)))
      .Add<Health>()
      .AddDisabled(new Stunned(7))
      .AddDisabled<Visible>()
      .Prepare();

    var entity = blueprint.Create();

    Assert.Equal(2, world.GetStatistics().ArchetypeCount);
    Assert.Equal(1, allocator.AllocateCalls);
    using (var read = world.Read()) {
      Assert.True(read.Has<Player>(entity));
      Assert.Equal(new Vector3(1, 2, 3), read.Get<Position>(entity).Value);
      Assert.Equal(0, read.Get<Health>(entity).Value);
      Assert.Equal(7, read.Get<Stunned>(entity).Seconds);
      Assert.False(read.IsEnabled<Stunned>(entity));
      Assert.False(read.IsEnabled<Visible>(entity));
      Assert.False(read.Has<Velocity>(entity));
    }

    world.ValidateInvariants();
  }

  [Fact]
  public void Components_that_can_be_disabled_start_enabled_unless_added_disabled() {
    using var world = CreateEnableableRuntime().CreateWorld();
    var entity = world.Blueprint().Add<Stunned>().AddDisabled<Visible>().Prepare().Create();
    using var read = world.Read();
    Assert.True(read.IsEnabled<Stunned>(entity));
    Assert.False(read.IsEnabled<Visible>(entity));
  }

  [Fact]
  public void Nothing_an_earlier_entity_left_in_the_row_survives() {
    using var world = CreateEnableableRuntime().CreateWorld();
    var blueprint = world.Blueprint().Add<Health>().Add<Stunned>().AddDisabled<Visible>().Prepare();
    blueprint.Create();
    var second = blueprint.Create();
    using (var write = world.Write()) {
      write.Set(second, new Health(9));
      write.Set(second, new Stunned(9));
      write.SetEnabled<Stunned>(second, false);
      write.SetEnabled<Visible>(second, true);
    }

    world.Destroy(second);
    var again = blueprint.Create();

    using var read = world.Read();
    Assert.Equal(0, read.Get<Health>(again).Value);
    Assert.Equal(0, read.Get<Stunned>(again).Seconds);
    Assert.True(read.IsEnabled<Stunned>(again));
    Assert.False(read.IsEnabled<Visible>(again));
  }

  [Fact]
  public void Given_values_replace_only_the_defaults_of_their_components() {
    using var world = CreateEnableableRuntime().CreateWorld();
    var blueprint = world.Blueprint()
      .Add(new Health(1))
      .Add(new Position(Vector3.UnitX))
      .Add(new Velocity(Vector3.UnitY))
      .AddDisabled(new Stunned(4))
      .Prepare();

    var one = blueprint.Create(new Stunned(5));
    var two = blueprint.Create(new Velocity(Vector3.One), new Health(2));
    var three = blueprint.Create(new Health(3), new Position(Vector3.One), new Stunned(6));
    var four = blueprint.Create(new Stunned(7), new Velocity(Vector3.Zero), new Position(Vector3.Zero), new Health(4));
    var none = blueprint.Create();

    Assert.Equal((1, Vector3.UnitX, Vector3.UnitY, 5f), Values(world, one));
    Assert.Equal((2, Vector3.UnitX, Vector3.One, 4f), Values(world, two));
    Assert.Equal((3, Vector3.One, Vector3.UnitY, 6f), Values(world, three));
    Assert.Equal((4, Vector3.Zero, Vector3.Zero, 7f), Values(world, four));
    Assert.Equal((1, Vector3.UnitX, Vector3.UnitY, 4f), Values(world, none));
    using var read = world.Read();
    Assert.False(read.IsEnabled<Stunned>(one));
  }

  [Fact]
  public void A_value_may_refer_to_a_component_of_the_same_world() {
    using var world = CreateRuntime().CreateWorld();
    var blueprint = world.Blueprint().Add<Health>().Prepare();
    var source = blueprint.Create(new Health(42));
    var query = world.Query().Read<Health>().Prepare();
    // The span outlives its scope on purpose: its memory still belongs to the World.
    ReadOnlySpan<Health> values = default;
    using (var scope = query.Read()) {
      foreach (var chunk in scope) values = chunk.Read<Health>();
    }

    var copy = blueprint.Create(in values[0]);

    using var read = world.Read();
    Assert.Equal(42, read.Get<Health>(copy).Value);
    Assert.Equal(42, read.Get<Health>(source).Value);
  }

  [Fact]
  public void An_empty_blueprint_creates_entities_without_components() {
    using var world = CreateRuntime().CreateWorld();
    var entity = world.Blueprint().Prepare().Create();
    Assert.True(world.Exists(entity));
    Assert.Equal(1, world.GetStatistics().ArchetypeCount);
    world.ValidateInvariants();
  }

  [Fact]
  public void Changing_the_builder_does_not_change_a_prepared_blueprint() {
    using var world = CreateRuntime().CreateWorld();
    var builder = world.Blueprint().Add(new Health(1));
    var first = builder.Prepare();
    var second = builder.Add<Player>().Prepare();
    var before = first.Create();
    var after = second.Create();
    using var read = world.Read();
    Assert.False(read.Has<Player>(before));
    Assert.True(read.Has<Player>(after));
    Assert.Equal(1, read.Get<Health>(after).Value);
  }

  [Fact]
  public void The_builder_refuses_a_repeated_component_and_a_tag_with_a_value_at_once() {
    using var world = CreateEnableableRuntime().CreateWorld();
    var builder = world.Blueprint().Add<Health>().Add<Stunned>();
    Assert.Throws<InvalidOperationException>(builder.Add<Health>);
    Assert.Throws<InvalidOperationException>(() => builder.Add(new Health(1)));
    Assert.Throws<InvalidOperationException>(builder.AddDisabled<Stunned>);
    Assert.Throws<InvalidOperationException>(() => builder.Add(default(Player)));
    Assert.Throws<InvalidOperationException>(() => builder.AddDisabled(default(Visible)));
    // What was refused left nothing behind.
    var entity = builder.Add<Player>().Prepare().Create();
    using var read = world.Read();
    Assert.True(read.Has<Player>(entity));
    Assert.False(read.Has<Visible>(entity));
    Assert.True(read.IsEnabled<Stunned>(entity));
  }

  [Fact]
  public void The_builder_refuses_a_component_that_is_not_registered() {
    using var world = CreateRuntime().CreateWorld();
    var builder = world.Blueprint();
    Assert.Throws<InvalidOperationException>(builder.Add<Stunned>);
  }

  [Fact]
  public void A_set_that_does_not_fit_in_a_chunk_fails_when_it_is_prepared() {
    using var world = CreateRuntime().CreateWorld();
    var builder = world.Blueprint().Add<Health>().Add<Oversized>();
    Assert.Throws<InvalidOperationException>(builder.Prepare);
    Assert.Equal(1, world.GetStatistics().ArchetypeCount);
    // The World can still be used.
    world.Blueprint().Add<Health>().Prepare().Create();
    world.ValidateInvariants();
  }

  [Fact]
  public void Values_the_blueprint_cannot_take_fail_before_anything_is_created() {
    using var world = CreateRuntime().CreateWorld();
    var blueprint = world.Blueprint().Add<Health>().Add<Player>().Prepare();
    Assert.Throws<InvalidOperationException>(() => blueprint.Create(default(Player)));
    Assert.Throws<InvalidOperationException>(() => blueprint.Create(new Position(Vector3.One)));
    Assert.Throws<InvalidOperationException>(() => blueprint.Create(new Health(1), new Position(Vector3.One)));
    Assert.Throws<ArgumentException>(() => blueprint.Create(new Health(1), new Health(2)));
    Assert.Equal(0u, world.EntityCount);
    Assert.Equal(0u, world.GetStatistics().AllocatedSlots);
    Assert.True(world.Exists(blueprint.Create(new Health(1))));
  }

  [Fact]
  public void Repeated_values_are_refused_in_any_position() {
    using var world = CreateRuntime().CreateWorld();
    var blueprint = world.Blueprint().Add<Health>().Add<Position>().Add<Velocity>().Prepare();
    var position = new Position(Vector3.One);
    var velocity = new Velocity(Vector3.One);
    Assert.Throws<ArgumentException>(() => blueprint.Create(new Health(1), in position, new Health(2)));
    Assert.Throws<ArgumentException>(() => blueprint.Create(in position, new Health(1), new Health(2)));
    Assert.Throws<ArgumentException>(() => blueprint.Create(new Health(1), in position, in velocity, new Health(2)));
    Assert.Throws<ArgumentException>(() => blueprint.Create(in velocity, in position, new Health(1), new Health(2)));
    Assert.Equal(0u, world.EntityCount);
  }

  [Fact]
  public void Preparing_and_creating_fail_while_any_access_is_active() {
    using var world = CreateRuntime().CreateWorld();
    var builder = world.Blueprint().Add<Health>();
    var blueprint = builder.Prepare();
    using (world.Read()) {
      Assert.Throws<InvalidOperationException>(builder.Prepare);
      Assert.Throws<InvalidOperationException>(() => blueprint.Create());
      Assert.Throws<InvalidOperationException>(() => blueprint.Create(new Health(1)));
      Assert.Throws<InvalidOperationException>(() => { blueprint.CreateMany(1).Dispose(); });
    }

    Assert.Equal(0u, world.EntityCount);
    Assert.True(world.Exists(blueprint.Create()));
  }

  [Fact]
  public void Everything_fails_after_the_world_is_disposed() {
    var world = CreateRuntime().CreateWorld();
    var builder = world.Blueprint().Add<Health>();
    var blueprint = builder.Prepare();
    world.Dispose();
    Assert.Throws<ObjectDisposedException>(world.Blueprint);
    Assert.Throws<ObjectDisposedException>(builder.Add<Position>);
    Assert.Throws<ObjectDisposedException>(builder.Prepare);
    Assert.Throws<ObjectDisposedException>(() => blueprint.Create());
    Assert.Throws<ObjectDisposedException>(() => blueprint.Create(new Health(1)));
    Assert.Throws<ObjectDisposedException>(() => { blueprint.CreateMany(1).Dispose(); });
  }

  [Theory]
  [MemberData(nameof(Stages))]
  public void A_creation_that_fails_leaves_nothing_behind(int stageValue) {
    var faults = new PreparationFaults();
    var allocator = new TrackingNativeAllocator();
    using var world = CreateEnableableRuntime().CreateWorld(allocator, faults);
    var blueprint = world.Blueprint().Add(new Health(5)).Prepare();
    faults.Arm((PreparationStage)stageValue);

    Assert.Throws<OutOfMemoryException>(() => blueprint.Create(new Health(6)));

    faults.Disarm();
    Assert.Equal(0u, world.EntityCount);
    Assert.Equal(0u, world.GetStatistics().AllocatedSlots);
    Assert.Equal(world.GetStatistics().ChunkCount, allocator.ActiveBlocks);
    world.ValidateInvariants();
    Assert.True(world.Exists(blueprint.Create()));
  }

  [Theory]
  [InlineData((int)PreparationStage.Archetype)]
  [InlineData((int)PreparationStage.QueryPublication)]
  [InlineData((int)PreparationStage.CreationPlan)]
  public void A_blueprint_can_be_prepared_again_after_a_failure(int stageValue) {
    var faults = new PreparationFaults();
    using var world = CreateEnableableRuntime().CreateWorld(new TrackingNativeAllocator(), faults);
    var builder = world.Blueprint().Add(new Health(5));
    faults.Arm((PreparationStage)stageValue);
    Assert.Throws<OutOfMemoryException>(builder.Prepare);
    faults.Disarm();
    var entity = builder.Prepare().Create();
    using var read = world.Read();
    Assert.Equal(5, read.Get<Health>(entity).Value);
  }

  [Fact]
  public void A_creation_is_a_change_of_every_component() {
    using var world = CreateRuntime().CreateWorld();
    var blueprint = world.Blueprint().Add<Health>().Add<Position>().Prepare();
    var health = world.Query().Read<Health>().Changed<Health>().Prepare();
    var position = world.Query().Read<Position>().Changed<Position>().Prepare();
    var first = blueprint.Create();
    Assert.Equal([first], Collect(health));
    Assert.Empty(Collect(health));
    var second = blueprint.Create(new Health(1));
    Assert.Equal([first, second], Collect(health));
    Assert.Equal([first, second], Collect(position));
  }

  [Fact]
  public void A_blueprint_creates_into_a_world_restored_from_a_snapshot() {
    var runtime = CreateRuntime();
    using var source = runtime.CreateWorld();
    source.Blueprint().Add(new Health(1)).Prepare().Create();
    var snapshot = new ArrayBufferWriter<byte>();
    WorldSnapshot.Write(source, snapshot);
    using var target = runtime.CreateWorld();
    var blueprint = target.Blueprint().Add(new Health(2)).Prepare();
    WorldSnapshot.Read(target, snapshot.WrittenSpan);

    var created = blueprint.Create();

    Assert.Equal(2u, target.EntityCount);
    using (var read = target.Read()) {
      Assert.Equal(2, read.Get<Health>(created).Value);
    }

    target.ValidateInvariants();
  }

  [Fact]
  public void Warm_creation_into_a_chunk_with_room_allocates_nothing() {
    var allocator = new TrackingNativeAllocator();
    using var world = CreateEnableableRuntime().CreateWorld(allocator);
    var blueprint = world.Blueprint().Add<Player>().Add<Position>().Add(new Health(3)).AddDisabled<Stunned>().Prepare();
    // One entity stays, so the chunk is never released.
    blueprint.Create();
    for (var iteration = 0; iteration < 8; iteration++) CreateAndDestroy(world, blueprint);
    var native = (allocator.AllocateCalls, allocator.FreeCalls);

    var before = AllocationMeasurement.Start();
    for (var iteration = 0; iteration < 256; iteration++) CreateAndDestroy(world, blueprint);
    var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

    Assert.Equal(0L, allocated);
    Assert.Equal(native, (allocator.AllocateCalls, allocator.FreeCalls));
    Assert.Equal(1u, world.EntityCount);
  }

  private static void CreateAndDestroy(World world, EntityBlueprint blueprint) {
    var position = new Position(Vector3.One);
    var first = blueprint.Create();
    var second = blueprint.Create(new Health(1));
    var third = blueprint.Create(new Health(1), in position, new Stunned(2));
    world.Destroy(first);
    world.Destroy(second);
    world.Destroy(third);
  }

  private static (int Health, Vector3 Position, Vector3 Velocity, float Stunned) Values(World world, Entity entity) {
    using var read = world.Read();
    return (read.Get<Health>(entity).Value, read.Get<Position>(entity).Value, read.Get<Velocity>(entity).Value,
      read.Get<Stunned>(entity).Seconds);
  }

  private static List<Entity> Collect(PreparedQuery query) {
    var entities = new List<Entity>();
    using var scope = query.Read();
    foreach (var chunk in scope) entities.AddRange(chunk.Entities);
    return entities;
  }
}

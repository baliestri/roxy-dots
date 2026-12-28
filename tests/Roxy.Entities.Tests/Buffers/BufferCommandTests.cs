// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using Roxy.Entities.Diagnostics;
using Roxy.Entities.Tests.Fixtures;
using static Roxy.Entities.Tests.Fixtures.TestBuffers;

namespace Roxy.Entities.Tests.Buffers;

[SuppressMessage("ReSharper", "AccessToDisposedClosure",
  Justification = "Every delegate runs before the method that creates it returns and disposes what it captures.")]
public sealed class BufferCommandTests {
  private const int SPAWNS = 32;

  [Theory]
  [InlineData(0, 0)]
  [InlineData(3, 1)]
  [InlineData(3, 9)]
  [InlineData(20, 30)]
  public void Commands_on_an_entity_apply_in_order(int added, int appended) {
    using var world = CreateBufferRuntime().CreateWorld();
    var entity = world.Create();
    using var commands = world.CreateCommandBuffer();
    commands.AddBuffer(entity, Items(added));
    commands.AppendToBuffer(entity, Items(appended, added));
    commands.AppendToBuffer(entity, new Item(added + appended));

    Assert.Equal(new PlaybackResult(3, -1, PlaybackError.None), commands.Playback());
    AssertItems(world, entity, Items(added + appended + 1));

    commands.Reset();
    commands.SetBuffer(entity, Items(appended, 100));
    Assert.True(commands.Playback().Succeeded);
    AssertItems(world, entity, Items(appended, 100));
    world.ValidateInvariants();
  }

  [Theory]
  [InlineData(0)]
  [InlineData(INLINE_ITEMS)]
  [InlineData(INLINE_ITEMS + 1)]
  [InlineData(100)]
  public void A_buffer_joins_the_creation_recorded_before_it(int count) {
    var allocator = new TrackingNativeAllocator();
    using var world = CreateBufferRuntime().CreateWorld(allocator);
    using var commands = world.CreateCommandBuffer();
    var created = commands.Create();
    commands.Add(created, new Health(5));
    commands.AddBuffer(created, Items(count));
    commands.Add<Player>(created);
    commands.AddBuffer(created, [new Outside(1), new Outside(2)]);
    commands.Add<Link>(created);

    Assert.Equal(new PlaybackResult(6, -1, PlaybackError.None), commands.Playback());

    // Only the empty archetype every World starts with and the final one exist.
    Assert.Equal(2, world.GetStatistics().ArchetypeCount);
    Assert.Equal(count > INLINE_ITEMS ? 2 : 1, world.GetStatistics().BufferBlockCount);
    var entity = commands.Resolve(created);
    AssertItems(world, entity, Items(count));
    using (var read = world.Read()) {
      Assert.Equal(5, read.Get<Health>(entity).Value);
      Assert.Equal([new Outside(1), new Outside(2)], read.GetBuffer<Outside>(entity).AsReadOnlySpan());
      Assert.True(read.GetBuffer<Link>(entity).IsEmpty);
    }

    world.ValidateInvariants();
  }

  [Fact]
  public void Commands_on_a_created_entity_that_do_not_join_it_are_applied_after_it() {
    using var world = CreateBufferRuntime().CreateWorld();
    using var commands = world.CreateCommandBuffer();
    var created = commands.Create();
    commands.AddBuffer(created, Items(2));
    commands.AppendToBuffer(created, Items(10, 2));
    commands.AddBuffer(created, [new Outside(3)]);
    commands.SetBuffer(created, [new Outside(4)]);
    commands.AppendToBuffer(created, new Outside(5));

    Assert.Equal(new PlaybackResult(6, -1, PlaybackError.None), commands.Playback());

    var entity = commands.Resolve(created);
    AssertItems(world, entity, Items(12));
    using var read = world.Read();
    Assert.Equal([new Outside(4), new Outside(5)], read.GetBuffer<Outside>(entity).AsReadOnlySpan());
  }

  [Fact]
  public void Elements_are_copied_when_the_command_is_recorded() {
    using var world = CreateBufferRuntime().CreateWorld();
    var entity = world.Create();
    using var commands = world.CreateCommandBuffer();
    var elements = Items(6);
    commands.AddBuffer(entity, elements);
    Array.Clear(elements);
    commands.AppendToBuffer(entity, elements.AsSpan(0, 1));
    elements[0] = new Item(9);

    Assert.True(commands.Playback().Succeeded);

    AssertItems(world, entity, [.. Items(6), default]);
  }

  [Fact]
  public void Elements_can_come_from_the_buffer_that_is_changed() {
    using var world = CreateBufferRuntime().CreateWorld();
    var entity = world.Create();
    world.AddBuffer(entity, Items(6));
    using var commands = world.CreateCommandBuffer();
    using (var read = world.Read()) {
      commands.AppendToBuffer(entity, read.GetBuffer<Item>(entity).AsReadOnlySpan());
      commands.AppendToBuffer(entity, in read.GetBuffer<Item>(entity)[5]);
    }

    Assert.True(commands.Playback().Succeeded);

    AssertItems(world, entity, [.. Items(6), .. Items(6), new Item(5)]);
  }

  [Fact]
  public void Commands_that_do_not_fit_the_entity_are_reported_and_change_nothing() {
    using var world = CreateBufferRuntime().CreateWorld();
    var with = world.Create();
    world.AddBuffer(with, Items(6));
    var without = world.Create();
    var dead = world.Create();
    world.Destroy(dead);

    AssertFails(world, PlaybackError.ComponentAlreadyPresent, commands => commands.AddBuffer(with, Items(1)));
    AssertFails(world, PlaybackError.ComponentAlreadyPresent, commands => commands.Add<Item>(with));
    AssertFails(world, PlaybackError.ComponentAbsent, commands => commands.SetBuffer(without, Items(1)));
    AssertFails(world, PlaybackError.ComponentAbsent, commands => commands.AppendToBuffer(without, Items(1)));
    AssertFails(world, PlaybackError.ComponentAbsent, commands => commands.AppendToBuffer(without, new Item(1)));
    AssertFails(world, PlaybackError.EntityNotAlive, commands => commands.AddBuffer(dead, Items(1)));
    AssertFails(world, PlaybackError.EntityNotAlive, commands => commands.SetBuffer(dead, Items(1)));

    AssertItems(world, with, Items(6));
    world.ValidateInvariants();
  }

  [Fact]
  public void A_repeated_buffer_ends_the_group_and_fails_on_its_own() {
    using var world = CreateBufferRuntime().CreateWorld();
    using var commands = world.CreateCommandBuffer();
    var created = commands.Create();
    commands.AddBuffer(created, Items(9));
    commands.AddBuffer(created, Items(1));

    Assert.Equal(new PlaybackResult(2, 2, PlaybackError.ComponentAlreadyPresent), commands.Playback());
    AssertItems(world, commands.Resolve(created), Items(9));
  }

  [Fact]
  public void Changing_the_contents_stamps_the_buffer_and_never_moves_the_entity() {
    using var world = CreateBufferRuntime().CreateWorld();
    var entity = world.Create();
    world.AddBuffer(entity, Items(1));
    world.Add(entity, new Health(1));
    var archetypes = world.GetStatistics().ArchetypeCount;
    var items = world.Query().Changed<Item>().Prepare();
    var health = world.Query().Changed<Health>().Prepare();
    using var commands = world.CreateCommandBuffer();
    Action<CommandBuffer>[] changes = [
      buffer => buffer.SetBuffer(entity, Items(3)),
      buffer => buffer.SetBuffer<Item>(entity, []),
      buffer => buffer.AppendToBuffer(entity, new Item(1)),
      buffer => buffer.AppendToBuffer(entity, Items(30))
    ];
    foreach (var change in changes) {
      Select(items);
      Select(health);
      commands.Reset();
      change(commands);
      Assert.True(commands.Playback().Succeeded);
      Assert.Equal([entity], Select(items));
      Assert.Empty(Select(health));
    }

    Assert.Equal(archetypes, world.GetStatistics().ArchetypeCount);
  }

  [Fact]
  public void Memory_that_runs_out_is_reported_and_changes_nothing() {
    var allocator = new TrackingNativeAllocator();
    using (var world = CreateBufferRuntime().CreateWorld(allocator)) {
      var entity = world.Create();
      world.AddBuffer(entity, Items(6));
      var other = world.Create();
      Action<CommandBuffer>[] changes = [
        commands => commands.SetBuffer(entity, Items(50)),
        commands => commands.AppendToBuffer(entity, Items(50)),
        commands => commands.AddBuffer(other, Items(50))
      ];
      foreach (var change in changes) {
        allocator.FailNextAllocation();
        AssertFails(world, PlaybackError.ResourceExhausted, change);
        AssertItems(world, entity, Items(6));
        Assert.Equal(1, world.GetStatistics().BufferBlockCount);
        using var read = world.Read();
        Assert.False(read.Has<Item>(other));
      }

      world.ValidateInvariants();
    }

    Assert.Equal(0, allocator.ActiveBlocks);
  }

  [Theory]
  // The memory of either buffer, then the chunk.
  [InlineData(0)]
  [InlineData(1)]
  [InlineData(2)]
  public void A_group_whose_memory_runs_out_once_leaks_nothing_and_is_applied_one_by_one(int allocations) {
    var allocator = new TrackingNativeAllocator();
    using (var world = CreateBufferRuntime().CreateWorld(allocator)) {
      using var commands = world.CreateCommandBuffer();
      var created = commands.Create();
      commands.AddBuffer(created, Items(9));
      commands.AddBuffer(created, [new Outside(7)]);
      allocator.FailAllocationAfter(allocations);

      Assert.Equal(new PlaybackResult(3, -1, PlaybackError.None), commands.Playback());

      Assert.Equal(1u, world.EntityCount);
      Assert.Equal(2, world.GetStatistics().BufferBlockCount);
      AssertItems(world, commands.Resolve(created), Items(9));
      world.ValidateInvariants();
    }

    Assert.Equal(0, allocator.ActiveBlocks);
  }

  [Theory]
  [InlineData((int)PreparationStage.EntityPage)]
  [InlineData((int)PreparationStage.TargetAppend)]
  [InlineData((int)PreparationStage.CreationPlan)]
  public void A_group_that_cannot_be_prepared_once_frees_the_memory_it_reserved(int stageValue) {
    var allocator = new TrackingNativeAllocator();
    var faults = new PreparationFaults();
    using (var world = CreateBufferRuntime().CreateWorld(allocator, faults)) {
      using var commands = world.CreateCommandBuffer();
      var created = commands.Create();
      commands.AddBuffer(created, Items(9));
      faults.Arm((PreparationStage)stageValue);

      Assert.True(commands.Playback().Succeeded);

      Assert.Equal(1, world.GetStatistics().BufferBlockCount);
      AssertItems(world, commands.Resolve(created), Items(9));
      world.ValidateInvariants();
    }

    Assert.Equal(0, allocator.ActiveBlocks);
  }

  [Fact]
  public void Random_commands_match_a_model() {
    var allocator = new TrackingNativeAllocator();
    using (var world = CreateBufferRuntime().CreateWorld(allocator)) {
      using var commands = world.CreateCommandBuffer();
      var random = new Random(43);
      var model = new Dictionary<Entity, List<Item>>();
      for (var round = 0; round < 60; round++) {
        commands.Reset();
        var created = new List<(DeferredEntity Deferred, List<Item> Items)>();
        for (var step = 0; step < 40; step++) {
          var elements = Items(random.Next(9), random.Next(1000));
          if (model.Count == 0 ||
              random.Next(3) == 0) {
            var deferred = commands.Create();
            var items = new List<Item>(elements);
            commands.AddBuffer(deferred, elements);
            if (random.Next(2) == 0) {
              commands.AppendToBuffer(deferred, new Item(step));
              items.Add(new Item(step));
            }

            created.Add((deferred, items));
            continue;
          }

          var (entity, contents) = model.ElementAt(random.Next(model.Count));
          switch (random.Next(5)) {
            case 0:
              commands.SetBuffer(entity, elements);
              contents.Clear();
              contents.AddRange(elements);
              break;
            case 1:
              commands.Destroy(entity);
              model.Remove(entity);
              break;
            default:
              commands.AppendToBuffer(entity, elements);
              contents.AddRange(elements);
              break;
          }
        }

        Assert.True(commands.Playback().Succeeded);
        foreach (var (deferred, items) in created) model.Add(commands.Resolve(deferred), items);
        world.ValidateInvariants();
      }

      Assert.Equal((uint)model.Count, world.EntityCount);
      foreach (var (entity, items) in model) AssertItems(world, entity, [.. items]);
    }

    Assert.Equal(0, allocator.ActiveBlocks);
  }

  [Fact]
  public void Recording_and_playback_allocate_no_managed_memory_after_warm_up() {
    using var world = CreateBufferRuntime().CreateWorld();
    using var commands = world.CreateCommandBuffer(SPAWNS * 4, SPAWNS * 64 * sizeof(long));
    var elements = Items(12);
    var spawned = new DeferredEntity[SPAWNS];
    // One entity stays, so the chunk is never released.
    world.AddBuffer(world.Create(), Items(1));
    for (var iteration = 0; iteration < 8; iteration++) SpawnAndDestroy(world, commands, spawned, elements);

    var before = AllocationMeasurement.Start();
    for (var iteration = 0; iteration < 16; iteration++) SpawnAndDestroy(world, commands, spawned, elements);
    var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

    Assert.Equal(0L, allocated);
    Assert.Equal(0, world.GetStatistics().BufferBlockCount);
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void A_parallel_traversal_records_them_in_the_order_of_the_rows(bool withWorkers) {
    using var pool = withWorkers ? new WorkerPool(3) : null;
    var builder = CreateBuilder();
    if (pool is not null) {
      builder.UseWorkers(pool);
    }

    using var world = builder.Build().CreateWorld();
    var blueprint = world.Blueprint().Add<Health>().AddBuffer(Items(2)).Prepare();
    using (var scope = blueprint.CreateMany(12_000)) {
      var value = 0;
      foreach (var chunk in scope)
        foreach (ref var health in chunk.Write<Health>())
          health = new Health(value++);
    }

    using var commands = world.CreateCommandBuffer();
    using (var scope = world.Query().Read<Health>().Prepare().Read()) {
      scope.ForEachParallel(new Recorder(), commands);
    }

    Assert.True(commands.Playback().Succeeded);

    var copies = 0;
    var query = world.Query().Read<Item>().Read<Health>().Prepare();
    using (var read = query.Read()) {
      foreach (var chunk in read) {
        var health = chunk.Read<Health>();
        var items = chunk.ReadBuffers<Item>();
        for (var row = 0; row < chunk.Count; row++) {
          var value = health[row].Value;
          copies += value < 0 ? 1 : 0;
          var expected = value < 0 ? Items(7, -value) : [.. Items(2), new Item(value)];
          Assert.Equal(expected, items[row].AsReadOnlySpan());
        }
      }
    }

    Assert.Equal(12_000, copies);
    world.ValidateInvariants();
  }

  private static void SpawnAndDestroy(World world, CommandBuffer commands, DeferredEntity[] spawned, Item[] elements) {
    commands.Reset();
    for (var index = 0; index < spawned.Length; index++) {
      spawned[index] = commands.Create();
      commands.AddBuffer(spawned[index], elements);
      commands.SetBuffer(spawned[index], elements.AsSpan(0, 3));
      commands.AppendToBuffer(spawned[index], elements);
    }

    if (!commands.Playback().Succeeded) {
      throw new InvalidOperationException("Playback failed.");
    }

    foreach (var deferred in spawned) world.Destroy(commands.Resolve(deferred));
  }

  private static void AssertFails(World world, PlaybackError error, Action<CommandBuffer> record) {
    using var commands = world.CreateCommandBuffer();
    record(commands);
    Assert.Equal(new PlaybackResult(0, 0, error), commands.Playback());
  }

  private static Entity[] Select(PreparedQuery query) {
    var entities = new List<Entity>();
    using var scope = query.Read();
    foreach (var chunk in scope) entities.AddRange(chunk.Entities);
    return [.. entities];
  }

  private static void AssertItems(World world, Entity entity, Item[] expected) {
    using var read = world.Read();
    Assert.Equal(expected, read.GetBuffer<Item>(entity).AsReadOnlySpan());
  }

  private sealed class Recorder : IReadChunkWork {
    public void Execute(QueryReadChunk chunk) {
      var health = chunk.Read<Health>();
      for (var row = 0; row < chunk.Count; row++) {
        var value = health[row].Value;
        chunk.Commands.AppendToBuffer(chunk.Entities[row], new Item(value));
        var created = chunk.Commands.Create();
        chunk.Commands.Add(created, new Health(-value - 1));
        chunk.Commands.AddBuffer(created, Items(7, value + 1));
      }
    }
  }
}

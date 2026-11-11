// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under zlib license.
// See the LICENSE file in the repository root for full license text.

using System.Numerics;
using Roxy.Entities.Registration;
using Roxy.Entities.Storage;
using Roxy.Entities.Tests.Fixtures;

namespace Roxy.Entities.Tests.Storage;

/// <summary>
///   Exercises the bit each chunk keeps per row for a component that can be disabled without a structural change.
/// </summary>
public sealed class EnableableStorageTests {
  private const int MANY = 3000;

  [Fact]
  public void Enableable_components_and_tags_start_enabled() {
    using var world = CreateWorld();
    var entity = world.Create();
    world.Add(entity, new Stunned(2));
    world.Add<Visible>(entity);
    using var commands = world.CreateCommandBuffer();
    var deferred = commands.Create();
    commands.Add(deferred, new Stunned(3));
    commands.Add<Visible>(deferred);
    Assert.True(commands.Playback().Succeeded);
    using var read = world.Read();
    Assert.True(read.IsEnabled<Stunned>(entity));
    Assert.True(read.IsEnabled<Visible>(entity));
    Assert.True(read.IsEnabled<Stunned>(commands.Resolve(deferred)));
    Assert.True(read.IsEnabled<Visible>(commands.Resolve(deferred)));
  }

  [Fact]
  public void Disabling_keeps_the_component_and_its_data() {
    using var world = CreateWorld();
    var entity = world.Create();
    world.Add(entity, new Stunned(2));
    world.Add<Visible>(entity);
    var archetypes = world.GetStatistics().ArchetypeCount;
    using (var write = world.Write()) {
      write.SetEnabled<Stunned>(entity, false);
      Assert.False(write.IsEnabled<Stunned>(entity));
      Assert.True(write.IsEnabled<Visible>(entity));
      write.SetEnabled<Visible>(entity, false);
      Assert.True(write.Has<Stunned>(entity));
      // The data stays readable and writable while the component is disabled.
      write.Get<Stunned>(entity).Seconds++;
    }

    using (var read = world.Read()) {
      Assert.False(read.IsEnabled<Stunned>(entity));
      Assert.False(read.IsEnabled<Visible>(entity));
      Assert.True(read.Has<Stunned>(entity));
      Assert.True(read.Has<Visible>(entity));
      Assert.Equal(3, read.Get<Stunned>(entity).Seconds);
    }

    using (var write = world.Write()) {
      write.SetEnabled<Stunned>(entity, true);
      write.SetEnabled<Stunned>(entity, true);
      Assert.True(write.IsEnabled<Stunned>(entity));
      Assert.False(write.IsEnabled<Visible>(entity));
    }

    // Nothing moved: enabling is not a structural change.
    Assert.Equal(archetypes, world.GetStatistics().ArchetypeCount);
    world.ValidateInvariants();
  }

  [Fact]
  public void Enabling_an_absent_component_or_a_dead_entity_is_rejected() {
    using var world = CreateWorld();
    var entity = world.Create();
    world.Add(entity, new Health(1));
    var dead = world.Create();
    world.Add(dead, new Stunned(1));
    world.Destroy(dead);
    using (var read = world.Read()) {
      Assert.Throws<InvalidOperationException>(() => IsEnabled<Stunned>(world, entity));
      Assert.Throws<InvalidOperationException>(() => IsEnabled<Visible>(world, entity));
      Assert.ThrowsAny<Exception>(() => IsEnabled<Stunned>(world, dead));
      Assert.True(read.Has<Health>(entity));
    }

    Assert.Throws<InvalidOperationException>(() => SetEnabled<Stunned>(world, entity, false));
    Assert.Throws<InvalidOperationException>(() => SetEnabled<Visible>(world, entity, true));
    Assert.ThrowsAny<Exception>(() => SetEnabled<Stunned>(world, dead, false));
    world.ValidateInvariants();
  }

  [Fact]
  public void State_follows_the_entity_through_migrations_and_removals_of_neighbors() {
    using var world = CreateWorld();
    var entities = new Entity[MANY];
    for (var index = 0; index < MANY; index++) {
      entities[index] = world.Create();
      world.Add(entities[index], new Stunned(index));
      world.Add<Visible>(entities[index]);
    }

    Assert.True(world.GetStatistics().ChunkCount > 2);
    using (var write = world.Write()) {
      for (var index = 0; index < MANY; index++) {
        write.SetEnabled<Stunned>(entities[index], index % 3 != 0);
        write.SetEnabled<Visible>(entities[index], index % 2 != 0);
      }
    }

    AssertStates(world, entities, static _ => true);
    // Migration by Add, swap with the last row by Destroy, and migration by Remove, in alternating states.
    for (var index = 0; index < MANY; index += 5) world.Add(entities[index], new Health(index));
    AssertStates(world, entities, static _ => true);
    for (var index = 0; index < MANY; index += 7) world.Destroy(entities[index]);
    AssertStates(world, entities, static index => index % 7 != 0);
    for (var index = 0; index < MANY; index += 10)
      if (index % 7 != 0) {
        world.Remove<Health>(entities[index]);
      }

    AssertStates(world, entities, static index => index % 7 != 0);
    // Losing one enableable type keeps the state of the other.
    for (var index = 1; index < MANY; index += 4)
      if (index % 7 != 0) {
        world.Remove<Visible>(entities[index]);
      }

    using var read = world.Read();
    for (var index = 0; index < MANY; index++) {
      if (index % 7 == 0) {
        continue;
      }

      Assert.Equal(index % 3 != 0, read.IsEnabled<Stunned>(entities[index]));
      Assert.Equal(index, read.Get<Stunned>(entities[index]).Seconds);
      Assert.Equal(index % 4 != 1, read.Has<Visible>(entities[index]));
    }

    world.ValidateInvariants();
  }

  [Fact]
  public void A_component_removed_and_added_again_comes_back_enabled() {
    using var world = CreateWorld();
    var entity = world.Create();
    world.Add(entity, new Stunned(1));
    world.Add<Visible>(entity);
    using (var write = world.Write()) {
      write.SetEnabled<Stunned>(entity, false);
      write.SetEnabled<Visible>(entity, false);
    }

    world.Remove<Stunned>(entity);
    world.Add(entity, new Stunned(2));
    using (var read = world.Read()) {
      Assert.True(read.IsEnabled<Stunned>(entity));
      Assert.False(read.IsEnabled<Visible>(entity));
    }

    world.Remove<Visible>(entity);
    world.Add<Visible>(entity);
    using (var read = world.Read()) {
      Assert.True(read.IsEnabled<Visible>(entity));
      Assert.True(read.IsEnabled<Stunned>(entity));
    }

    // A row reused after a destruction does not inherit the state of the entity that was there.
    using (var write = world.Write()) {
      write.SetEnabled<Stunned>(entity, false);
    }

    world.Destroy(entity);
    var next = world.Create();
    world.Add(next, new Stunned(3));
    world.Add<Visible>(next);
    using var after = world.Read();
    Assert.True(after.IsEnabled<Stunned>(next));
  }

  [Fact]
  public void Enableable_types_cost_one_bit_per_row_and_other_layouts_do_not_change() {
    var registry = CreateRuntime().Components;
    var position = registry.Resolve<Position>();
    var velocity = registry.Resolve<Velocity>();
    var stunned = registry.Resolve<Stunned>();
    var visible = registry.Resolve<Visible>();
    Assert.False(position.IsEnableable);
    Assert.True(stunned.IsEnableable);
    Assert.True(visible.IsEnableable);
    Assert.True(visible.IsTag);

    // The approved example keeps its capacity and offsets.
    var plain = ChunkLayout.Create([position, velocity]);
    Assert.Equal(408, plain.Capacity);
    Assert.Equal(6528, plain.GetColumn(position.Id).Offset);
    Assert.Equal(11456, plain.GetColumn(velocity.Id).Offset);
    Assert.True(plain.EnableColumns.IsEmpty);
    Assert.False(plain.TryGetEnableColumn(position.Id, out var _));

    RegisteredComponent[] components = [position, stunned, visible];
    var layout = ChunkLayout.Create(components);
    var disabledTwin = ChunkLayout.Create([
      position, stunned with { IsEnableable = false }, visible with { IsEnableable = false }
    ]);
    Assert.True(layout.Capacity < disabledTwin.Capacity);
    Assert.True(Fits(components, layout.Capacity));
    Assert.False(Fits(components, layout.Capacity + 1));
    Assert.Equal(2, layout.EnableColumns.Length);
    Assert.True(layout.TryGetEnableColumn(stunned.Id, out var stunnedBits));
    Assert.True(layout.TryGetEnableColumn(visible.Id, out var visibleBits));
    Assert.False(layout.TryGetEnableColumn(position.Id, out var _));
    // The bit columns come after the data and do not overlap each other.
    var bytes = (layout.Capacity + 7) / 8;
    var data = layout.GetColumn(stunned.Id);
    Assert.True(stunnedBits.Offset >= data.Offset + layout.Capacity * data.ElementSize);
    Assert.Equal(stunnedBits.Offset + bytes, visibleBits.Offset);
    Assert.True(visibleBits.Offset + bytes <= ChunkLayout.PAYLOAD_BYTES);

    // An enableable tag alone: 16 bytes of entity and one bit per row.
    Assert.Equal(1016, ChunkLayout.Create([visible]).Capacity);
    Assert.Equal(1024, ChunkLayout.Create([visible with { IsEnableable = false }]).Capacity);
  }

  [Fact]
  public void Changing_the_state_stamps_the_version_of_the_component() {
    using var world = CreateWorld();
    var entity = world.Create();
    world.Add(entity, new Position(Vector3.Zero));
    world.Add(entity, new Stunned(1));
    world.Add<Visible>(entity);
    var position = world.GetColumnVersion<Position>(entity);
    var stunned = world.GetColumnVersion<Stunned>(entity);
    var visible = world.GetColumnVersion<Visible>(entity);
    using (var write = world.Write()) {
      Assert.True(write.IsEnabled<Stunned>(entity));
      write.SetEnabled<Stunned>(entity, false);
    }

    Assert.Equal(world.ChangeVersion, world.GetColumnVersion<Stunned>(entity));
    Assert.True(world.GetColumnVersion<Stunned>(entity) > stunned);
    Assert.Equal(visible, world.GetColumnVersion<Visible>(entity));
    Assert.Equal(position, world.GetColumnVersion<Position>(entity));
    using (var write = world.Write()) {
      // A tag has no data, yet enabling it is a change of its own.
      write.SetEnabled<Visible>(entity, false);
    }

    Assert.Equal(world.ChangeVersion, world.GetColumnVersion<Visible>(entity));
    Assert.True(world.GetColumnVersion<Stunned>(entity) < world.ChangeVersion);
    using (var read = world.Read()) {
      Assert.False(read.IsEnabled<Visible>(entity));
    }

    Assert.Equal(position, world.GetColumnVersion<Position>(entity));
    // A tag that cannot be disabled has nothing to version.
    world.Add<Player>(entity);
    Assert.Throws<InvalidOperationException>(() => world.GetColumnVersion<Player>(entity));
  }

  [Fact]
  public void Reading_and_changing_the_state_allocates_nothing() {
    using var world = CreateWorld();
    var entity = world.Create();
    world.Add(entity, new Stunned(1));
    world.Add<Visible>(entity);
    long enabled = 0;
    for (var iteration = 0; iteration < 128; iteration++) enabled += Toggle(world, entity, iteration);
    var before = AllocationMeasurement.Start();
    for (var iteration = 0; iteration < 1000; iteration++) enabled += Toggle(world, entity, iteration);
    var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
    Assert.Equal(0L, allocated);
    Assert.Equal(564, enabled);
  }

  private static int Toggle(World world, Entity entity, int iteration) {
    using (var write = world.Write()) {
      write.SetEnabled<Stunned>(entity, iteration % 2 == 0);
      write.SetEnabled<Visible>(entity, iteration % 2 != 0);
    }

    using var read = world.Read();
    return read.IsEnabled<Stunned>(entity) && !read.IsEnabled<Visible>(entity) ? 1 : 0;
  }

  private static void AssertStates(World world, Entity[] entities, Func<int, bool> alive) {
    using (var read = world.Read()) {
      for (var index = 0; index < entities.Length; index++) {
        if (!alive(index)) {
          continue;
        }

        Assert.Equal(index % 3 != 0, read.IsEnabled<Stunned>(entities[index]));
        Assert.Equal(index % 2 != 0, read.IsEnabled<Visible>(entities[index]));
        Assert.Equal(index, read.Get<Stunned>(entities[index]).Seconds);
      }
    }

    world.ValidateInvariants();
  }

  private static bool IsEnabled<T>(World world, Entity entity) where T : unmanaged, IEnableableComponent {
    using var read = world.Read();
    return read.IsEnabled<T>(entity);
  }

  private static void SetEnabled<T>(World world, Entity entity, bool enabled)
    where T : unmanaged, IEnableableComponent {
    using var write = world.Write();
    write.SetEnabled<T>(entity, enabled);
  }

  // An independent statement of the layout rule: entities, aligned data columns, then one bit column per
  // enableable type.
  private static bool Fits(ReadOnlySpan<RegisteredComponent> components, int count) {
    long cursor = count * 16;
    foreach (var component in components)
      if (!component.IsTag) {
        cursor = (cursor + 63) / 64 * 64 + (long)count * component.StorageSize;
      }

    foreach (var component in components)
      if (component.IsEnableable) {
        cursor += (count + 7) / 8;
      }

    return cursor <= ChunkLayout.PAYLOAD_BYTES;
  }

  private static Runtime CreateRuntime()
    => new RuntimeBuilder()
      .RegisterComponent<Position>(nameof(Position))
      .RegisterComponent<Velocity>(nameof(Velocity))
      .RegisterComponent<Health>(nameof(Health))
      .RegisterTag<Player>(nameof(Player))
      .RegisterComponent<Stunned>(nameof(Stunned))
      .RegisterTag<Visible>(nameof(Visible))
      .Build();

  private static World CreateWorld()
    => CreateRuntime().CreateWorld();

  [Component]
  private struct Stunned(float seconds) : IEnableableComponent {
    public float Seconds = seconds;
  }

  [Tag]
  private readonly struct Visible : IEnableableComponent;
}

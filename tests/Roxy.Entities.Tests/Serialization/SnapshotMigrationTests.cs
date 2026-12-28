// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Buffers;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Roxy.Entities.Serialization;

namespace Roxy.Entities.Tests.Serialization;

/// <summary>Restores snapshots of a runtime with older types into one where they were renamed, changed or removed.</summary>
public sealed class SnapshotMigrationTests {
  private const ulong OLD_LAYOUT = 0xA1;
  private const ulong NEW_LAYOUT = 0xB2;

  [Fact]
  public void Renamed_components_tags_and_resources_restore_as_the_current_types() {
    var old = new RuntimeBuilder()
      .RegisterComponent<Speed>("Velocity", OLD_LAYOUT)
      .RegisterTag<Enemy>("Monster")
      .RegisterTag<Asleep>("Sleeping")
      .RegisterResource<Score>("Points", OLD_LAYOUT)
      .Build();
    using var source = old.CreateWorld();
    var entity = source.Create();
    source.Add(entity, new Speed { Value = 4 });
    source.Add<Enemy>(entity);
    source.Add<Asleep>(entity);
    Disable<Asleep>(source, entity);
    source.SetResource(new Score { Value = 9 });

    using var target = new RuntimeBuilder()
      .RenameComponent<Speed>("Velocity")
      .RegisterResource<Score>("Score", OLD_LAYOUT)
      .RegisterTag<Asleep>("Asleep")
      .RegisterTag<Enemy>("Enemy")
      .RegisterComponent<Speed>("Speed", OLD_LAYOUT)
      .RenameComponent<Enemy>("Monster")
      .RenameComponent<Asleep>("Sleeping")
      .RenameResource<Score>("Points")
      .Build().CreateWorld();
    WorldSnapshot.Read(target, Save(source));

    var restored = Rebind(entity, target);
    using var read = target.Read();
    Assert.Equal(4, read.Get<Speed>(restored).Value);
    Assert.True(read.Has<Enemy>(restored));
    Assert.False(read.IsEnabled<Asleep>(restored));
    Assert.Equal(9, read.Resource<Score>().Value);
    Assert.Equal(source.GetColumnVersion<Speed>(entity), target.GetColumnVersion<Speed>(restored));
    Assert.Equal(source.GetColumnVersion<Asleep>(entity), target.GetColumnVersion<Asleep>(restored));
  }

  [Fact]
  public void A_component_that_grows_is_converted_and_its_full_chunks_are_split() {
    using var source = OldHealthRuntime().CreateWorld();
    var entities = PopulateHealth(source, 2000);

    using var target = NewHealthRuntime().CreateWorld();
    WorldSnapshot.Read(target, Save(source));

    Assert.Equal(source.ChangeVersion, target.ChangeVersion);
    Assert.Equal((uint)entities.Length, target.EntityCount);
    Assert.True(target.GetStatistics().ChunkCount > source.GetStatistics().ChunkCount);
    AssertSplitInsideAByte(target);
    using (var read = target.Read()) {
      for (var index = 0; index < entities.Length; index++) {
        var entity = Rebind(entities[index], target);
        var health = read.Get<Health>(entity);
        Assert.Equal(index, health.Current);
        Assert.Equal(1000, health.Max);
        Assert.Equal(index * 2L, health.Shield);
        Assert.Equal((byte)index, read.Get<Team>(entity).Value);
        Assert.Equal(index % 3 != 0, read.IsEnabled<Health>(entity));
        Assert.Equal(source.GetColumnVersion<HealthV1>(entities[index]), target.GetColumnVersion<Health>(entity));
        Assert.Equal(source.GetColumnVersion<Team>(entities[index]), target.GetColumnVersion<Team>(entity));
      }
    }

    Assert.Equal(Entities(source), Entities(target));
  }

  [Fact]
  public void A_restored_world_keeps_working_and_saves_the_current_layout() {
    using var source = OldHealthRuntime().CreateWorld();
    var entities = PopulateHealth(source, 1200);
    source.Destroy(entities[7]);
    using var target = NewHealthRuntime().CreateWorld();
    WorldSnapshot.Read(target, Save(source));

    var created = target.Create();
    Assert.Equal(entities[7].Index, created.Index);
    target.Add(created, new Health { Current = 5, Max = 6, Shield = 7 });
    target.Add(created, new Team { Value = 8 });
    for (var index = 100; index < 900; index++) target.Destroy(Rebind(entities[index], target));
    for (var index = 0; index < 50; index++) target.Remove<Team>(Rebind(entities[index + 1000], target));

    // The second snapshot needs no migration, so a runtime without any reads it.
    using var second = new RuntimeBuilder()
      .RegisterComponent<Health>("Health", NEW_LAYOUT)
      .RegisterComponent<Team>("Team")
      .Build().CreateWorld();
    WorldSnapshot.Read(second, Save(target));
    Assert.Equal(target.EntityCount, second.EntityCount);
    using var read = second.Read();
    Assert.Equal(7, read.Get<Health>(Rebind(created, second)).Shield);
    for (var index = 900; index < entities.Length; index++) {
      var entity = Rebind(entities[index], second);
      Assert.Equal(index, read.Get<Health>(entity).Current);
      Assert.Equal(index % 3 != 0, read.IsEnabled<Health>(entity));
      Assert.Equal(index is < 1000 or >= 1050, read.Has<Team>(entity));
    }
  }

  [Fact]
  public void An_old_layout_can_convert_through_a_newer_one() {
    using var source = new RuntimeBuilder().RegisterResource<ScoreV1>("Score", OLD_LAYOUT).Build().CreateWorld();
    source.SetResource(new ScoreV1 { Value = 3 });
    using var target = new RuntimeBuilder()
      .RegisterResource<Score>("Score", NEW_LAYOUT)
      .MigrateResource<ScoreV1, Score>("Score", OLD_LAYOUT)
      .MigrateResource<ScoreV2, Score>("Score", 0xC3)
      .Build().CreateWorld();
    WorldSnapshot.Read(target, Save(source));
    using var read = target.Read();
    Assert.Equal(301, read.Resource<Score>().Value);
  }

  [Fact]
  public void A_resource_of_any_size_is_converted() {
    using var source = new RuntimeBuilder().RegisterResource<Weather>("Map").Build().CreateWorld();
    source.SetResource(new Weather { Rain = 5 });
    using var target = new RuntimeBuilder()
      .RegisterResource<Map>("Map")
      .MigrateResource<MapV1, Map>("Map", 0)
      .Build().CreateWorld();
    WorldSnapshot.Read(target, Save(source));
    using var read = target.Read();
    Assert.Equal(5, read.Resource<Map>().First);
    Assert.Equal(6, read.Resource<Map>().Last);
  }

  [Fact]
  public void Dropped_components_and_resources_disappear_and_their_entities_stay() {
    var old = new RuntimeBuilder()
      .RegisterComponent<Mana>("Mana", OLD_LAYOUT)
      .RegisterTag<Enemy>("Enemy")
      .RegisterTag<Asleep>("Asleep")
      .RegisterComponent<Speed>("Speed")
      .RegisterResource<Weather>("Weather")
      .RegisterResource<Score>("Score")
      .Build();
    using var source = old.CreateWorld();
    var plain = source.Create();
    source.Add(plain, new Speed { Value = 1 });
    var enchanted = source.Create();
    source.Add(enchanted, new Mana { Value = 50 });
    source.Add(enchanted, new Speed { Value = 2 });
    source.Add<Enemy>(enchanted);
    source.Add<Asleep>(enchanted);
    var spirit = source.Create();
    source.Add(spirit, new Mana { Value = 60 });
    source.SetResource(new Weather { Rain = 1 });
    source.SetResource(new Score { Value = 8 });
    using (var saved = source.Read()) {
      Assert.Equal(60, saved.Get<Mana>(spirit).Value);
      Assert.Equal(1, saved.Resource<Weather>().Rain);
    }

    using var target = new RuntimeBuilder()
      .DropComponent("Mana").DropComponent("Enemy").DropComponent("Asleep").DropResource("Weather")
      .RegisterComponent<Speed>("Speed")
      .RegisterResource<Score>("Score")
      .Build().CreateWorld();
    WorldSnapshot.Read(target, Save(source));

    Assert.Equal(3u, target.EntityCount);
    Assert.True(target.Exists(Rebind(spirit, target)));
    // Both entities with a Speed ended up with the same composition, so they share an archetype.
    Assert.Equal(2, target.GetStatistics().ArchetypeCount);
    using (var read = target.Read()) {
      Assert.Equal(1, read.Get<Speed>(Rebind(plain, target)).Value);
      Assert.Equal(2, read.Get<Speed>(Rebind(enchanted, target)).Value);
      Assert.False(read.Has<Speed>(Rebind(spirit, target)));
      Assert.Equal(8, read.Resource<Score>().Value);
    }

    target.Add(Rebind(spirit, target), new Speed { Value = 3 });
    using var after = target.Read();
    Assert.Equal(3, after.Get<Speed>(Rebind(spirit, target)).Value);
  }

  [Fact]
  public void Two_saved_components_can_become_one_type_but_not_on_the_same_entity() {
    var old = new RuntimeBuilder()
      .RegisterComponent<HealthV1>("Hp", OLD_LAYOUT)
      .RegisterComponent<Speed>("Life", NEW_LAYOUT)
      .Build();
    using var source = old.CreateWorld();
    var first = source.Create();
    source.Add(first, new HealthV1 { Value = 1 });
    var second = source.Create();
    source.Add(second, new Speed { Value = 2 });
    var runtime = new RuntimeBuilder()
      .RegisterComponent<Health>("Health", 0xC3)
      .MigrateComponent<HealthV1, Health>("Hp", OLD_LAYOUT)
      .MigrateComponent<HealthV1, Health>("Life", NEW_LAYOUT)
      .Build();

    using (var target = runtime.CreateWorld()) {
      WorldSnapshot.Read(target, Save(source));
      using var read = target.Read();
      Assert.Equal(1, read.Get<Health>(Rebind(first, target)).Current);
      Assert.Equal(2, read.Get<Health>(Rebind(second, target)).Current);
    }

    source.Add(first, new Speed { Value = 3 });
    using var refused = runtime.CreateWorld();
    var error = Assert.Throws<InvalidOperationException>(() => WorldSnapshot.Read(refused, Save(source)));
    Assert.Contains("'Hp'", error.Message, StringComparison.Ordinal);
    Assert.Contains("'Life'", error.Message, StringComparison.Ordinal);
  }

  [Fact]
  public void Two_saved_resources_cannot_become_one_type() {
    using var source = new RuntimeBuilder()
      .RegisterResource<ScoreV1>("Points")
      .RegisterResource<Score>("Score")
      .Build().CreateWorld();
    source.SetResource(new ScoreV1 { Value = 1 });
    source.SetResource(new Score { Value = 2 });
    using var target = new RuntimeBuilder()
      .RegisterResource<Score>("Score")
      .MigrateResource<ScoreV1, Score>("Points", 0)
      .Build().CreateWorld();
    var error = Assert.Throws<InvalidOperationException>(() => WorldSnapshot.Read(target, Save(source)));
    Assert.Contains("'Points'", error.Message, StringComparison.Ordinal);
    Assert.Contains("'Score'", error.Message, StringComparison.Ordinal);
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void Handles_in_converted_data_name_the_target_and_a_remapper_sees_the_current_layout(bool useRemapper) {
    var old = new RuntimeBuilder()
      .RegisterComponent<OrderV1>("Order", OLD_LAYOUT)
      .RegisterResource<OrderV1>("Last", OLD_LAYOUT)
      .Build();
    using var source = old.CreateWorld();
    var leader = source.Create();
    var follower = source.Create();
    source.Add(follower, new OrderV1 { Target = leader });
    source.SetResource(new OrderV1 { Target = leader });

    var builder = new RuntimeBuilder()
      .RegisterComponent<Order>("Command", NEW_LAYOUT)
      .RegisterResource<Order>("LastCommand", NEW_LAYOUT)
      .MigrateComponent<OrderV1, Order>("Order", OLD_LAYOUT)
      .MigrateResource<OrderV1, Order>("Last", OLD_LAYOUT);
    if (!useRemapper) {
      builder.MapEntityReferences(static (ref Order order, EntityReferenceMap map) =>
        order.Target = map.Map(order.Target));
    }

    using var target = builder.Build().CreateWorld();
    var remapper = new OrderRemapper();
    WorldSnapshot.Read(target, Save(source), new SnapshotOptions { EntityRemapper = useRemapper ? remapper : null });

    using var read = target.Read();
    var component = read.Get<Order>(Rebind(follower, target));
    Assert.Equal(Rebind(leader, target), component.Target);
    Assert.Equal(1, component.Priority);
    var resource = read.Resource<Order>();
    Assert.Equal(Rebind(leader, target), resource.Target);
    Assert.Equal(1, resource.Priority);
    Assert.Equal(useRemapper ? ["Command", "LastCommand"] : [], remapper.Names);
  }

  [Fact]
  public void Gaining_the_ability_to_be_disabled_starts_enabled_and_losing_it_forgets_the_state() {
    var old = new RuntimeBuilder()
      .RegisterComponent<Speed>("Speed", OLD_LAYOUT)
      .RegisterComponent<HealthV1>("Health", OLD_LAYOUT)
      .Build();
    using var source = old.CreateWorld();
    var entities = new Entity[1100];
    for (var index = 0; index < entities.Length; index++) {
      entities[index] = source.Create();
      source.Add(entities[index], new Speed { Value = index });
      source.Add(entities[index], new HealthV1 { Value = index });
    }

    using (var write = source.Write()) {
      foreach (var entity in entities) write.SetEnabled<HealthV1>(entity, false);
    }

    using var target = new RuntimeBuilder()
      .RegisterComponent<Boost>("Speed", OLD_LAYOUT)
      .RegisterComponent<Life>("Health", OLD_LAYOUT)
      .MigrateComponent<SpeedV1, Boost>("Speed", OLD_LAYOUT)
      .MigrateComponent<LifeV1, Life>("Health", OLD_LAYOUT)
      .Build().CreateWorld();
    WorldSnapshot.Read(target, Save(source));

    using (var read = target.Read()) {
      for (var index = 0; index < entities.Length; index++) {
        var entity = Rebind(entities[index], target);
        Assert.True(read.IsEnabled<Boost>(entity));
        Assert.Equal(index, read.Get<Boost>(entity).Value);
        Assert.Equal(index, read.Get<Life>(entity).Value);
      }
    }

    var rows = 0;
    using var query = target.Query().Read<Boost>().Read<Life>().Prepare().Read();
    foreach (var chunk in query)
      for (var row = 0; row < chunk.Count; row++)
        rows += chunk.Matches(row) ? 1 : 0;
    Assert.Equal(entities.Length, rows);
  }

  [Fact]
  public void An_old_component_can_stay_registered_and_be_split_with_queries() {
    using var source = OldHealthRuntime().CreateWorld();
    var entities = PopulateHealth(source, 20);
    using var target = new RuntimeBuilder()
      .RegisterComponent<Health>("Health", NEW_LAYOUT)
      .RegisterComponent<Speed>("Speed")
      .RegisterComponent<Team>("Team")
      .RegisterComponent<HealthV1>("HealthV1", OLD_LAYOUT)
      .RenameComponent<HealthV1>("Health")
      .Build().CreateWorld();
    WorldSnapshot.Read(target, Save(source));

    using var commands = target.CreateCommandBuffer();
    using (var read = target.Query().Read<HealthV1>().Prepare().Read()) {
      foreach (var chunk in read) {
        var values = chunk.Read<HealthV1>();
        for (var row = 0; row < chunk.Count; row++) {
          commands.Add(chunk.Entities[row], new Health { Current = values[row].Value });
          commands.Add(chunk.Entities[row], new Speed { Value = 1 });
          commands.Remove<HealthV1>(chunk.Entities[row]);
        }
      }
    }

    Assert.True(commands.Playback().Succeeded);
    using var after = target.Read();
    for (var index = 0; index < entities.Length; index++) {
      var entity = Rebind(entities[index], target);
      Assert.Equal(index, after.Get<Health>(entity).Current);
      Assert.True(after.Has<Speed>(entity));
      Assert.False(after.Has<HealthV1>(entity));
    }
  }

  [Fact]
  public void An_exception_from_a_migration_reaches_the_caller() {
    using var source = new RuntimeBuilder().RegisterComponent<Speed>("Speed", OLD_LAYOUT).Build().CreateWorld();
    source.Add(source.Create(), new Speed { Value = 1 });
    using var target = new RuntimeBuilder()
      .RegisterComponent<Mana>("Mana", NEW_LAYOUT)
      .MigrateComponent<BrokenV1, Mana>("Speed", OLD_LAYOUT)
      .Build().CreateWorld();
    Assert.Throws<NotSupportedException>(() => WorldSnapshot.Read(target, Save(source)));
  }

  [Fact]
  public void Resources_left_out_of_the_restore_need_no_migration() {
    using var source = new RuntimeBuilder().RegisterResource<Weather>("Weather").Build().CreateWorld();
    source.SetResource(new Weather { Rain = 1 });
    using var target = new RuntimeBuilder().Build().CreateWorld();
    WorldSnapshot.Read(target, Save(source), new SnapshotOptions { IncludeResources = false });
    Assert.Equal(0u, target.EntityCount);
  }

  [Fact]
  public void A_truncated_snapshot_is_refused_at_every_length() {
    var (snapshot, runtime) = SaveSmallWorld();
    for (var length = 0; length < snapshot.Length; length++) {
      using var refused = runtime.CreateWorld();
      var prefix = snapshot.AsMemory(0, length);
      Assert.Throws<InvalidDataException>(() => WorldSnapshot.Read(refused, prefix.Span));
    }

    using var target = runtime.CreateWorld();
    WorldSnapshot.Read(target, snapshot);
    Assert.Equal(9u, target.EntityCount);
  }

  [Fact]
  public void A_damaged_byte_never_fails_in_an_unexpected_way() {
    // Skips the header, whose slot count decides how much memory is asked for before anything else is read.
    const int HEADER_BYTES = 44;
    var (snapshot, runtime) = SaveSmallWorld();
    var refusals = 0;
    for (var index = HEADER_BYTES; index < snapshot.Length; index++)
      foreach (var mask in new byte[] { 0x01, 0x80, 0xFF }) {
        var damaged = (byte[])snapshot.Clone();
        damaged[index] ^= mask;
        using var target = runtime.CreateWorld();
        try {
          WorldSnapshot.Read(target, damaged);
        }
        catch (Exception exception) when (exception is InvalidDataException or InvalidOperationException) {
          refusals++;
        }
      }

    Assert.True(refusals > 0);
  }

  // Nine entities with a component to convert, one to drop and a tag to drop, and the same for resources.
  private static (byte[] Snapshot, Runtime Target) SaveSmallWorld() {
    var old = new RuntimeBuilder()
      .RegisterComponent<HealthV1>("Health", OLD_LAYOUT)
      .RegisterComponent<Mana>("Mana", OLD_LAYOUT)
      .RegisterTag<Asleep>("Asleep")
      .RegisterResource<ScoreV1>("Score", OLD_LAYOUT)
      .RegisterResource<Weather>("Weather")
      .Build();
    using var source = old.CreateWorld();
    for (var index = 0; index < 9; index++) {
      var entity = source.Create();
      source.Add(entity, new HealthV1 { Value = index });
      source.Add(entity, new Mana { Value = index });
      source.Add<Asleep>(entity);
    }

    source.SetResource(new ScoreV1 { Value = 1 });
    source.SetResource(new Weather { Rain = 1 });
    return (Save(source), new RuntimeBuilder()
      .RegisterComponent<Health>("Health", NEW_LAYOUT)
      .MigrateComponent<HealthV1, Health>("Health", OLD_LAYOUT)
      .DropComponent("Mana").DropComponent("Asleep")
      .RegisterResource<Score>("Score", NEW_LAYOUT)
      .MigrateResource<ScoreV1, Score>("Score", OLD_LAYOUT)
      .DropResource("Weather")
      .Build());
  }

  private static Runtime OldHealthRuntime()
    => new RuntimeBuilder()
      .RegisterComponent<HealthV1>("Health", OLD_LAYOUT)
      .RegisterComponent<Team>("Team")
      .Build();

  private static Runtime NewHealthRuntime()
    => new RuntimeBuilder()
      .RegisterComponent<Health>("Health", NEW_LAYOUT)
      .RegisterComponent<Team>("Team")
      .MigrateComponent<HealthV1, Health>("Health", OLD_LAYOUT)
      .Build();

  // Each entity is written in its own acquisition, so the chunks end up with different versions.
  private static Entity[] PopulateHealth(World world, int count) {
    var entities = new Entity[count];
    for (var index = 0; index < count; index++) {
      var entity = entities[index] = world.Create();
      world.Add(entity, new HealthV1 { Value = index });
      world.Add(entity, new Team { Value = (byte)index });
      if (index % 3 == 0) {
        Disable<HealthV1>(world, entity);
      }
    }

    return entities;
  }

  private static void AssertSplitInsideAByte(World world) {
    using var read = world.Query().Read<Team>().Prepare().Read();
    foreach (var chunk in read) {
      Assert.NotEqual(0, chunk.Count % 8);
      return;
    }
  }

  private static List<(uint Index, uint Generation)> Entities(World world) {
    var entities = new List<(uint, uint)>();
    using var read = world.Query().Read<Team>().Prepare().Read();
    foreach (var chunk in read)
      foreach (var entity in chunk.Entities)
        entities.Add((entity.Index, entity.Generation));
    return entities;
  }

  private static void Disable<T>(World world, Entity entity) where T : unmanaged, IEnableableComponent {
    using var write = world.Write();
    write.SetEnabled<T>(entity, false);
  }

  private static byte[] Save(World world) {
    var buffer = new ArrayBufferWriter<byte>();
    WorldSnapshot.Write(world, buffer);
    return buffer.WrittenSpan.ToArray();
  }

  private static Entity Rebind(Entity entity, World target) {
    var span = MemoryMarshal.CreateSpan(ref entity, 1);
    MemoryMarshal.Cast<Entity, ulong>(span)[0] = target.Id;
    return entity;
  }

  private struct HealthV1 : IEnableableComponent, IMigratesTo<Health> {
    public int Value;

    public readonly Health Migrate()
      => new() { Current = Value, Max = 1000, Shield = Value * 2L };
  }

  [StructLayout(LayoutKind.Sequential)]
  private struct Health : IEnableableComponent {
    public int Current;
    public int Max;
    public long Shield;
  }

  private struct Team : IComponent {
    public byte Value;
  }

  private struct Speed : IComponent {
    public int Value;
  }

  private struct Boost : IEnableableComponent {
    public int Value;
  }

  private struct Life : IComponent {
    public int Value;
  }

  private struct Mana : IComponent {
    public int Value;
  }

  private struct Enemy : IComponent;

  private struct Asleep : IEnableableComponent;

  private struct ScoreV1 : IMigratesTo<Score> {
    public byte Value;

    public readonly Score Migrate()
      => new ScoreV2 { Value = (short)(Value * 100) }.Migrate();
  }

  private struct ScoreV2 : IMigratesTo<Score> {
    public short Value;

    public readonly Score Migrate()
      => new() { Value = Value + 1 };
  }

  private struct Score {
    public int Value;
  }

  private struct Weather {
    public int Rain;
  }

  // Too large for the buffer on the stack.
  [StructLayout(LayoutKind.Explicit, Size = 1000)]
  private struct Map {
    [FieldOffset(0)]
    public int First;

    [FieldOffset(996)]
    public int Last;
  }

  private struct OrderV1 : IComponent, IMigratesTo<Order> {
    public Entity Target;

    public readonly Order Migrate()
      => new() { Priority = 1, Target = Target };
  }

  [StructLayout(LayoutKind.Sequential)]
  private struct Order : IComponent {
    public long Priority;
    public Entity Target;
  }

  private sealed class OrderRemapper : IEntityRemapper {
    public List<string> Names { get; } = [];

    public void RemapComponent(string displayName, Span<byte> rawData, int count, int stride, ulong sourceWorldId,
      ulong targetWorldId) {
      Assert.Equal(1, count);
      Assert.Equal(Unsafe.SizeOf<Order>(), stride);
      Patch(displayName, rawData, sourceWorldId, targetWorldId);
    }

    public void RemapResource(string displayName, Span<byte> rawData, ulong sourceWorldId, ulong targetWorldId)
      => Patch(displayName, rawData, sourceWorldId, targetWorldId);

    private void Patch(string displayName, Span<byte> rawData, ulong sourceWorldId, ulong targetWorldId) {
      Names.Add(displayName);
      Assert.Equal(Unsafe.SizeOf<Order>(), rawData.Length);
      ref var target = ref MemoryMarshal.Cast<byte, ulong>(rawData)[1];
      Assert.Equal(sourceWorldId, target);
      target = targetWorldId;
    }
  }

#pragma warning disable CS0649 // Only a restore fills these fields, from the bytes of the snapshot.
  private struct SpeedV1 : IMigratesTo<Boost> {
    public int Value;

    public readonly Boost Migrate()
      => new() { Value = Value };
  }

  private struct LifeV1 : IMigratesTo<Life> {
    public int Value;

    public readonly Life Migrate()
      => new() { Value = Value };
  }

  private struct BrokenV1 : IMigratesTo<Mana> {
    public int Value;

    public readonly Mana Migrate()
      => throw new NotSupportedException(Value.ToString(CultureInfo.InvariantCulture));
  }

  private struct MapV1 : IMigratesTo<Map> {
    public int Value;

    public readonly Map Migrate()
      => new() { First = Value, Last = Value + 1 };
  }
#pragma warning restore CS0649
}

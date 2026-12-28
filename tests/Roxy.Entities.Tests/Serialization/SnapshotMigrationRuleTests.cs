// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Buffers;
using System.Runtime.InteropServices;
using Roxy.Entities.Serialization;

namespace Roxy.Entities.Tests.Serialization;

/// <summary>Which registered type a saved one becomes, and which declarations a runtime refuses.</summary>
public sealed class SnapshotMigrationRuleTests {
  private const ulong OLD_LAYOUT = 0xA1;
  private const ulong NEW_LAYOUT = 0xB2;
  private const ulong OTHER_LAYOUT = 0xC3;

  [Theory]
  // The current type, registered with another hash, is not a match.
  [InlineData(OLD_LAYOUT, NEW_LAYOUT, OLD_LAYOUT, 1010)]
  // Equal hashes come before a type whose hash is unknown.
  [InlineData(OLD_LAYOUT, 0UL, OLD_LAYOUT, 1010)]
  [InlineData(OLD_LAYOUT, OLD_LAYOUT, 0UL, 10)]
  // With the same hash in both, the bytes already have the current layout.
  [InlineData(OLD_LAYOUT, OLD_LAYOUT, OLD_LAYOUT, 10)]
  // An unknown hash is enough when nothing else matches.
  [InlineData(OLD_LAYOUT, NEW_LAYOUT, 0UL, 1010)]
  [InlineData(OLD_LAYOUT, 0UL, NEW_LAYOUT, 10)]
  public void Equal_hashes_choose_the_layout(ulong saved, ulong current, ulong old, int expected) {
    var runtime = Current(current).MigrateComponent<OldValue, Value>("Value", old)
      .MigrateResource<OldValue, Value>("Value", old).Build();
    Assert.Equal((expected, expected), Restore(runtime, Save("Value", saved)));
  }

  [Fact]
  public void Without_hashes_the_size_can_be_enough() {
    var runtime = Current(NEW_LAYOUT).MigrateComponent<SmallValue, Value>("Value", OLD_LAYOUT)
      .MigrateResource<SmallValue, Value>("Value", OLD_LAYOUT).Build();
    Assert.Equal((10, 10), Restore(runtime, Save("Value", 0)));
    using var source = new RuntimeBuilder().RegisterComponent<SmallValue>("Value")
      .RegisterResource<SmallValue>("Value").Build().CreateWorld();
    source.Add(source.Create(), new SmallValue { Data = 7 });
    source.SetResource(new SmallValue { Data = 8 });
    Assert.Equal((2007, 2008), Restore(runtime, Save(source)));
  }

  [Fact]
  public void Without_hashes_two_layouts_of_one_size_are_ambiguous() {
    var component = Current(NEW_LAYOUT).MigrateComponent<OldValue, Value>("Value", OLD_LAYOUT).Build();
    AssertAmbiguous(component, "component");
    var resource = Current(NEW_LAYOUT).MigrateResource<OldValue, Value>("Value", OLD_LAYOUT).Build();
    AssertAmbiguous(resource, "resource");
  }

  [Fact]
  public void A_migration_can_claim_the_snapshots_without_hashes() {
    var runtime = Current(NEW_LAYOUT)
      .MigrateComponent<OldValue, Value>("Value", OLD_LAYOUT, true)
      .MigrateResource<OldValue, Value>("Value", OLD_LAYOUT, true)
      .MigrateComponent<OlderValue, Value>("Value", OTHER_LAYOUT)
      .MigrateResource<OlderValue, Value>("Value", OTHER_LAYOUT)
      .Build();
    Assert.Equal((1010, 1010), Restore(runtime, Save("Value", 0)));
    Assert.Equal((1010, 1010), Restore(runtime, Save("Value", OLD_LAYOUT)));
    Assert.Equal((3010, 3010), Restore(runtime, Save("Value", OTHER_LAYOUT)));
    Assert.Equal((10, 10), Restore(runtime, Save("Value", NEW_LAYOUT)));
  }

  [Fact]
  public void Two_types_with_one_former_name_are_told_apart_by_their_layout() {
    var builder = new RuntimeBuilder()
      .RegisterComponent<Value>("First", OLD_LAYOUT).RenameComponent<Value>("Value")
      .RegisterComponent<OldValue>("Second", NEW_LAYOUT).RenameComponent<OldValue>("Value")
      .RegisterResource<Value>("Value");
    Assert.Equal((10, 10), Restore(builder.Build(), Save("Value", OLD_LAYOUT)));

    var ambiguous = new RuntimeBuilder()
      .RegisterComponent<Value>("First", OLD_LAYOUT).RenameComponent<Value>("Value")
      .RegisterComponent<OldValue>("Second", OLD_LAYOUT).RenameComponent<OldValue>("Value")
      .RegisterResource<Value>("Value").Build();
    using var target = ambiguous.CreateWorld();
    var error = Assert.Throws<InvalidOperationException>(() => WorldSnapshot.Read(target, Save("Value", OLD_LAYOUT)));
    Assert.Contains("ambiguous", error.Message, StringComparison.Ordinal);
  }

  [Fact]
  public void A_registered_tag_comes_before_a_renamed_one() {
    using var source = new RuntimeBuilder().RegisterTag<Marked>("Mark").Build().CreateWorld();
    var entity = source.Create();
    source.Add<Marked>(entity);
    using var target = new RuntimeBuilder()
      .RegisterTag<Marked>("Mark").RegisterTag<Chosen>("Chosen").RenameComponent<Chosen>("Mark")
      .Build().CreateWorld();
    WorldSnapshot.Read(target, Save(source));
    Assert.Equal(1, Count<Marked>(target));
    Assert.Equal(0, Count<Chosen>(target));
  }

  [Fact]
  public void A_type_that_nothing_handles_is_refused_with_what_was_saved() {
    // A tag that gained data is not converted: it has no value to convert.
    using var tagged = new RuntimeBuilder().RegisterTag<Marked>("Value").Build().CreateWorld();
    tagged.Add<Marked>(tagged.Create());
    AssertRefused(Current(NEW_LAYOUT).MigrateComponent<OldValue, Value>("Value", 0).Build(), Save(tagged),
      "component 'Value'", "a tag");

    var snapshot = Save("Value", OLD_LAYOUT);
    AssertRefused(new RuntimeBuilder().Build(), snapshot, "component 'Value'", "not registered",
      "4 bytes", "layout hash 0x00000000000000A1");
    AssertRefused(Current(NEW_LAYOUT).MigrateComponent<OldValue, Value>("Value", OTHER_LAYOUT).Build(), snapshot,
      "component 'Value'", "layout hash 0x00000000000000A1");
    AssertRefused(new RuntimeBuilder().DropComponent("Value").RegisterResource<Value>("Value", NEW_LAYOUT).Build(),
      snapshot, "resource 'Value'", "layout hash 0x00000000000000A1");
  }

  [Fact]
  public void A_declaration_for_a_type_that_is_not_registered_only_matters_to_a_snapshot_that_needs_it() {
    var runtime = new RuntimeBuilder()
      .RenameComponent<Marked>("Mark").RenameResource<SmallValue>("Small")
      .MigrateComponent<OldValue, Value>("Value", OLD_LAYOUT)
      .RegisterComponent<SmallValue>("Small")
      .Build();
    using (var source = runtime.CreateWorld()) {
      source.Add(source.Create(), new SmallValue { Data = 1 });
      using var target = runtime.CreateWorld();
      WorldSnapshot.Read(target, Save(source));
      Assert.Equal(1u, target.EntityCount);
    }

    AssertRefused(runtime, Save("Value", OLD_LAYOUT), "component 'Value'", nameof(Value), "not registered");
  }

  [Fact]
  public void Version_1_snapshots_are_migrated_by_name_and_size() {
    // The bytes of WorldSnapshotLayoutTests: Position { X = 7, Y = 9 }, the tag Player and SimConfig { Tick = 5 }.
    using var target = new RuntimeBuilder()
      .RegisterComponent<Wide>("Position", NEW_LAYOUT)
      .MigrateComponent<Pair, Wide>("Position", OLD_LAYOUT)
      .DropComponent("Player")
      .RegisterResource<Value>("Config", NEW_LAYOUT)
      .RenameResource<Value>("SimConfig")
      .Build().CreateWorld();
    WorldSnapshot.Read(target, WorldSnapshotLayoutTests.Version1Snapshot);
    using (var read = target.Query().Read<Wide>().Prepare().Read()) {
      foreach (var chunk in read) {
        Assert.Equal(7, chunk.Read<Wide>()[0].X);
        Assert.Equal(9, chunk.Read<Wide>()[0].Y);
      }
    }

    using var resources = target.Read();
    Assert.Equal(5, resources.Resource<Value>().Data);
  }

  [Fact]
  public void Build_refuses_to_drop_a_name_that_is_in_use() {
    AssertBuildFails(new RuntimeBuilder().DropComponent("Value").RegisterComponent<Value>("Value"), "'Value'");
    AssertBuildFails(new RuntimeBuilder().DropComponent("Value").RenameComponent<Value>("Value"), "'Value'");
    AssertBuildFails(new RuntimeBuilder().DropResource("Value").RegisterResource<Value>("Value"), "'Value'");
    AssertBuildFails(new RuntimeBuilder().DropResource("Value").MigrateResource<OldValue, Value>("Value", 1),
      "'Value'");
    // Components and resources have separate names.
    Assert.NotNull(new RuntimeBuilder().DropResource("Value").RegisterComponent<Value>("Value").Build());
  }

  [Fact]
  public void Build_refuses_migrations_that_cannot_be_told_apart() {
    AssertBuildFails(Current(NEW_LAYOUT)
      .MigrateComponent<OldValue, Value>("Value", OLD_LAYOUT)
      .MigrateComponent<OlderValue, Value>("Value", OLD_LAYOUT), "'Value'");
    AssertBuildFails(Current(NEW_LAYOUT)
      .MigrateResource<OldValue, Value>("Value", OLD_LAYOUT, true)
      .MigrateResource<OlderValue, Value>("Value", OTHER_LAYOUT, true), "'Value'");
    // Another size or another name is another layout.
    Assert.NotNull(Current(NEW_LAYOUT)
      .MigrateComponent<OldValue, Value>("Value", OLD_LAYOUT, true)
      .MigrateComponent<SmallValue, Value>("Value", OLD_LAYOUT, true)
      .MigrateComponent<OlderValue, Value>("Former", OLD_LAYOUT, true).Build());
  }

  [Fact]
  public void Build_refuses_to_claim_snapshots_that_the_runtime_itself_would_write() {
    AssertBuildFails(Current(0).MigrateComponent<OldValue, Value>("Value", OLD_LAYOUT, true), "'Value'");
    AssertBuildFails(Current(0).MigrateResource<OldValue, Value>("Value", OLD_LAYOUT, true), "'Value'");
    Assert.NotNull(Current(0).MigrateComponent<SmallValue, Value>("Value", OLD_LAYOUT, true).Build());
    Assert.NotNull(Current(0).MigrateComponent<OldValue, Value>("Former", OLD_LAYOUT, true).Build());
  }

  [Fact]
  public void Build_refuses_to_migrate_to_a_tag()
    => AssertBuildFails(new RuntimeBuilder().RegisterTag<Marked>("Mark")
      .MigrateComponent<MarkedV1, Marked>("Mark", OLD_LAYOUT), "'Mark'");

  [Fact]
  public void Equal_declarations_can_be_repeated() {
    var builder = Current(NEW_LAYOUT);
    for (var repetition = 0; repetition < 2; repetition++)
      builder.MigrateComponent<OldValue, Value>("Value", OLD_LAYOUT, true)
        .MigrateResource<OldValue, Value>("Value", OLD_LAYOUT, true)
        // Its own name is redundant, not a second candidate.
        .RenameComponent<Value>("Former").RenameComponent<Value>("Value")
        .DropComponent("Gone").DropResource("Gone");

    var runtime = builder.Build();
    Assert.Equal((1010, 1010), Restore(runtime, Save("Value", 0)));
  }

  [Fact]
  public void Names_are_required_and_a_built_runtime_accepts_no_more() {
    var builder = new RuntimeBuilder();
    foreach (var name in new[] { "", " " }) {
      Assert.Throws<ArgumentException>(() => builder.RenameComponent<Value>(name));
      Assert.Throws<ArgumentException>(() => builder.RenameResource<Value>(name));
      Assert.Throws<ArgumentException>(() => builder.MigrateComponent<OldValue, Value>(name, 1));
      Assert.Throws<ArgumentException>(() => builder.MigrateResource<OldValue, Value>(name, 1));
      Assert.Throws<ArgumentException>(() => builder.DropComponent(name));
      Assert.Throws<ArgumentException>(() => builder.DropResource(name));
    }

    builder.Build();
    Assert.Throws<InvalidOperationException>(() => builder.RenameComponent<Value>("Value"));
    Assert.Throws<InvalidOperationException>(() => builder.RenameResource<Value>("Value"));
    Assert.Throws<InvalidOperationException>(() => builder.MigrateComponent<OldValue, Value>("Value", 1));
    Assert.Throws<InvalidOperationException>(() => builder.MigrateResource<OldValue, Value>("Value", 1));
    Assert.Throws<InvalidOperationException>(() => builder.DropComponent("Value"));
    Assert.Throws<InvalidOperationException>(() => builder.DropResource("Value"));
  }

  private static RuntimeBuilder Current(ulong layoutHash)
    => new RuntimeBuilder().RegisterComponent<Value>("Value", layoutHash)
      .RegisterResource<Value>("Value", layoutHash);

  // One entity with a component of value 10 and a resource of value 10, both under one name.
  private static byte[] Save(string name, ulong layoutHash) {
    using var source = new RuntimeBuilder().RegisterComponent<Value>(name, layoutHash)
      .RegisterResource<Value>(name, layoutHash).Build().CreateWorld();
    source.Add(source.Create(), new Value { Data = 10 });
    source.SetResource(new Value { Data = 10 });
    return Save(source);
  }

  private static byte[] Save(World world) {
    var buffer = new ArrayBufferWriter<byte>();
    WorldSnapshot.Write(world, buffer);
    return buffer.WrittenSpan.ToArray();
  }

  private static (int Component, int Resource) Restore(Runtime runtime, byte[] snapshot) {
    using var target = runtime.CreateWorld();
    WorldSnapshot.Read(target, snapshot);
    var component = 0;
    using (var query = target.Query().Read<Value>().Prepare().Read()) {
      foreach (var chunk in query) component += chunk.Read<Value>()[0].Data;
    }

    using var read = target.Read();
    return (component, read.Resource<Value>().Data);
  }

  private static int Count<T>(World world) where T : unmanaged, IComponent {
    var count = 0;
    using var query = world.Query().All<T>().Prepare().Read();
    foreach (var chunk in query) count += chunk.Count;
    return count;
  }

  private static void AssertAmbiguous(Runtime runtime, string kind)
    => AssertRefused(runtime, Save("Value", 0), $"{kind} 'Value'", "ambiguous", nameof(Value), nameof(OldValue));

  private static void AssertRefused(Runtime runtime, byte[] snapshot, params string[] expected) {
    using var target = runtime.CreateWorld();
    var error = Assert.Throws<InvalidOperationException>(() => WorldSnapshot.Read(target, snapshot));
    foreach (var text in expected) Assert.Contains(text, error.Message, StringComparison.Ordinal);
  }

  private static void AssertBuildFails(RuntimeBuilder builder, string expected) {
    var error = Assert.Throws<InvalidOperationException>(builder.Build);
    Assert.Contains(expected, error.Message, StringComparison.Ordinal);
  }

  private struct Value : IComponent {
    public int Data;
  }

  private struct SmallValue : IComponent, IMigratesTo<Value> {
    public short Data;

    public readonly Value Migrate()
      => new() { Data = Data + 2000 };
  }

  [StructLayout(LayoutKind.Sequential)]
  private struct Wide : IComponent {
    public long X;
    public long Y;
  }

  private struct Marked : IComponent;

  private struct Chosen : IComponent;

#pragma warning disable CS0649 // Only a restore fills these fields, from the bytes of the snapshot.
  private struct OldValue : IComponent, IMigratesTo<Value> {
    public int Data;

    public readonly Value Migrate()
      => new() { Data = Data + 1000 };
  }

  private struct OlderValue : IMigratesTo<Value> {
    public int Data;

    public readonly Value Migrate()
      => new() { Data = Data + 3000 };
  }

  [StructLayout(LayoutKind.Sequential)]
  private struct Pair : IMigratesTo<Wide> {
    public int X;
    public int Y;

    public readonly Wide Migrate()
      => new() { X = X, Y = Y };
  }

  private struct MarkedV1 : IMigratesTo<Marked> {
    public int Data;

    public readonly Marked Migrate()
      => default;
  }
#pragma warning restore CS0649
}

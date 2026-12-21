// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Diagnostics;
using Roxy.Entities.Registration;
using Roxy.Entities.Storage;
using Roxy.Entities.Tests.Fixtures;

namespace Roxy.Entities.Tests.Storage;

public sealed class ArchetypeTests {
  [Fact]
  public void Composition_order_and_hash_collision_do_not_change_identity() {
    var runtime = CreateRuntime();
    var position = runtime.Components.Resolve<Position>().Id;
    var velocity = runtime.Components.Resolve<Velocity>().Id;
    var registry = new ArchetypeRegistry(runtime.Components, new ConstantHashComparer());

    var first = registry.GetOrCreate([position, velocity]);
    var same = registry.GetOrCreate([velocity, position, position]);
    var different = registry.GetOrCreate([position]);

    Assert.Same(first, same);
    Assert.NotSame(first, different);
    Assert.Equal(2, registry.Count);
  }

  [Fact]
  public void Signature_sorts_deduplicates_and_owns_its_input() {
    ComponentTypeId[] input = [new(3), new(1), new(3), new(2), new(1)];
    var signature = ArchetypeSignature.Create(input);

    Assert.Equal(new ComponentTypeId[] { new(3), new(1), new(3), new(2), new(1) }, input);
    input[0] = new ComponentTypeId(99);
    var snapshot = signature.Ids.ToArray();
    snapshot[0] = new ComponentTypeId(100);

    Assert.Equal(new ComponentTypeId(100), snapshot[0]);
    Assert.Equal(new ComponentTypeId[] { new(1), new(2), new(3) }, signature.Ids.ToArray());
  }

  [Fact]
  public void Signature_equality_compares_the_full_sequence_and_handles_null_and_other_types() {
    var signature = ArchetypeSignature.Create([new ComponentTypeId(1), new ComponentTypeId(2), new ComponentTypeId(3)]);
    var same = ArchetypeSignature.Create([
      new ComponentTypeId(3), new ComponentTypeId(2), new ComponentTypeId(1), new ComponentTypeId(2)
    ]);

    Assert.True(signature.Equals(same));
    Assert.True(signature.Equals((object)same));
    Assert.True(signature.Equals(signature));
    Assert.False(signature.Equals(null));
    Assert.False(signature.Equals(new object()));
    Assert.False(signature.Equals(ArchetypeSignature.Create([new ComponentTypeId(1), new ComponentTypeId(2)])));
    Assert.False(signature.Equals(ArchetypeSignature.Create([
      new ComponentTypeId(1), new ComponentTypeId(2), new ComponentTypeId(4)
    ])));
    Assert.False(signature.Equals(ArchetypeSignature.Create([
      new ComponentTypeId(1), new ComponentTypeId(3), new ComponentTypeId(4)
    ])));
    Assert.Equal(signature.GetHashCode(), same.GetHashCode());
  }

  [Fact]
  public void Signature_hash_includes_each_canonical_id() {
    var signature = ArchetypeSignature.Create([
      new ComponentTypeId(3), new ComponentTypeId(1), new ComponentTypeId(2), new ComponentTypeId(1)
    ]);
    var expected = new HashCode();
    expected.Add(new ComponentTypeId(1));
    expected.Add(new ComponentTypeId(2));
    expected.Add(new ComponentTypeId(3));

    Assert.Equal(expected.ToHashCode(), signature.GetHashCode());
  }

  [Fact]
  public void Empty_signature_and_archetype_are_lazy_canonical_and_retained() {
    var registry = new ArchetypeRegistry(CreateRuntime().Components);
    Assert.Equal(0, registry.Count);
    Assert.Empty(registry.Archetypes);

    var empty = registry.GetOrCreate([]);
    registry.GetOrCreate([new ComponentTypeId(1)]);

    Assert.Same(empty, registry.GetOrCreate([]));
    Assert.True(empty.Signature.Ids.IsEmpty);
    Assert.True(empty.Layout.Columns.IsEmpty);
    Assert.Equal(1024, empty.Layout.Capacity);
    Assert.False(empty.Contains(new ComponentTypeId(1)));
    Assert.Equal(ArchetypeSignature.Create([]), empty.Signature);
    Assert.Equal(2, registry.Count);
    Assert.Same(empty, registry.Archetypes[0]);
  }

  [Fact]
  public void Published_archetypes_have_positive_unique_ids_and_complete_layouts() {
    var components = CreateRuntime().Components;
    var position = components.Resolve<Position>().Id;
    var velocity = components.Resolve<Velocity>().Id;
    var player = components.Resolve<Player>().Id;
    var registry = new ArchetypeRegistry(components);
    var first = registry.GetOrCreate([velocity, player, position]);
    var second = registry.GetOrCreate([player]);

    Assert.Equal(1u, first.Id);
    Assert.Equal(2u, second.Id);
    Assert.Equal(408, first.Layout.Capacity);
    Assert.Equal(6528, first.Layout.GetColumn(position).Offset);
    Assert.Equal(11456, first.Layout.GetColumn(velocity).Offset);
    Assert.Equal(2, first.Layout.Columns.Length);
    Assert.True(first.Contains(position));
    Assert.True(first.Contains(velocity));
    Assert.True(first.Contains(player));
    Assert.False(first.Contains(default));
    Assert.False(first.Contains(components.Resolve<Health>().Id));
    Assert.True(second.Layout.Columns.IsEmpty);
    Assert.Equal(new[] { first, second }, registry.Archetypes);
  }

  [Fact]
  public void Published_collection_cannot_be_mutated_and_input_alias_does_not_change_lookup() {
    var components = CreateRuntime().Components;
    var position = components.Resolve<Position>().Id;
    ComponentTypeId[] input = [position];
    var registry = new ArchetypeRegistry(components);
    var archetype = registry.GetOrCreate(input);
    input[0] = components.Resolve<Velocity>().Id;

    Assert.Same(archetype, registry.GetOrCreate([position]));
    Assert.NotSame(archetype, registry.GetOrCreate(input));
    var list = Assert.IsAssignableFrom<IList<Archetype>>(registry.Archetypes);
    Assert.True(list.IsReadOnly);
    Assert.Throws<NotSupportedException>(list.Clear);
    Assert.Equal(2, registry.Count);
  }

  [Theory]
  [InlineData(0)]
  [InlineData(-1)]
  [InlineData(7)]
  [InlineData(int.MaxValue)]
  public void Invalid_local_ids_do_not_publish_an_archetype(int invalidId) {
    var registry = new ArchetypeRegistry(CreateRuntime().Components);

    Assert.Throws<ArgumentOutOfRangeException>(()
      => registry.GetOrCreate([new ComponentTypeId(1), new ComponentTypeId(invalidId)]));
    Assert.Equal(0, registry.Count);
    Assert.Empty(registry.Archetypes);
    Assert.Equal(1u, registry.GetOrCreate([new ComponentTypeId(1)]).Id);
  }

  [Fact]
  public void Layout_uses_registry_local_ids_not_a_global_type_mapping() {
    var components = new RuntimeBuilder().RegisterTag<Player>(nameof(Player))
      .RegisterComponent<Health>(nameof(Health)).RegisterComponent<Position>(nameof(Position)).Build().Components;
    var position = components.Resolve<Position>();
    var health = components.Resolve<Health>();
    var player = components.Resolve<Player>();
    var registry = new ArchetypeRegistry(components);
    var archetype = registry.GetOrCreate([position.Id, player.Id, health.Id]);

    Assert.Equal(new[] { player.Id, health.Id, position.Id }, archetype.Signature.Ids.ToArray());
    Assert.Equal(4, archetype.Layout.GetColumn(health.Id).ElementSize);
    Assert.Equal(12, archetype.Layout.GetColumn(position.Id).ElementSize);
    Assert.Equal(2, archetype.Layout.Columns.Length);
  }

  [Fact]
  public void Oversized_layout_never_publishes_a_partial_entry() {
    var components = CreateRuntime().Components;
    var registry = new ArchetypeRegistry(components);
    var existing = registry.GetOrCreate([]);
    var oversized = components.Resolve<Oversized>().Id;

    for (var attempt = 0; attempt < 2; attempt++) {
      Assert.Throws<InvalidOperationException>(() => registry.GetOrCreate([oversized]));
      Assert.Equal(1, registry.Count);
      Assert.Same(existing, Assert.Single(registry.Archetypes));
    }

    Assert.Equal(2u, registry.GetOrCreate([components.Resolve<Position>().Id]).Id);
  }

  [Fact]
  public void Archetype_failpoint_leaves_no_partial_entry_and_retry_is_canonical() {
    var faults = new PreparationFaults();
    var components = CreateRuntime().Components;
    var registry = new ArchetypeRegistry(components, faults: faults);
    var existing = registry.GetOrCreate([]);
    var position = components.Resolve<Position>().Id;
    faults.Arm(PreparationStage.Archetype);

    Assert.Same(existing, registry.GetOrCreate([]));
    Assert.Throws<OutOfMemoryException>(() => registry.GetOrCreate([position]));
    Assert.Equal(1, registry.Count);
    Assert.Same(existing, Assert.Single(registry.Archetypes));

    var retry = registry.GetOrCreate([position]);
    Assert.Equal(2u, retry.Id);
    Assert.Same(retry, registry.GetOrCreate([position, position]));
    Assert.Equal(2, registry.Count);
    Assert.Equal(12, retry.Layout.GetColumn(position).ElementSize);
  }
}

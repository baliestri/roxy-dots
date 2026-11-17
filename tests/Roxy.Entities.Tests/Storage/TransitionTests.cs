// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Diagnostics;
using Roxy.Entities.Registration;
using Roxy.Entities.Storage;

namespace Roxy.Entities.Tests.Storage;

public sealed class TransitionTests {
  [Fact]
  public void Add_plan_copies_shared_data_and_is_cached() {
    var components = CreateRuntime().Components;
    var position = components.Resolve<Position>();
    var velocity = components.Resolve<Velocity>();
    var registry = new ArchetypeRegistry(components);
    var source = registry.GetOrCreate([position.Id]);
    var planner = new TransitionPlanner(registry);
    var plan = planner.Add(source, velocity);

    Assert.Same(plan, planner.Add(source, velocity));
    Assert.Equal(1, plan.Copies.Length);
    Assert.Equal(source.Layout.GetColumn(position.Id).Offset, plan.Copies[0].SourceOffset);
    Assert.Equal(plan.Destination.Layout.GetColumn(position.Id).Offset, plan.Copies[0].DestinationOffset);
    Assert.Equal(12, plan.Copies[0].Size);
    Assert.Equal(408, plan.Destination.Layout.Capacity);
    Assert.Equal(6528, plan.Copies[0].DestinationOffset);
    Assert.Equal(11456, plan.Destination.Layout.GetColumn(velocity.Id).Offset);
    Assert.Same(registry.GetOrCreate([velocity.Id, position.Id]), plan.Destination);
  }

  [Fact]
  public void Remove_data_copies_only_surviving_columns_and_reuses_canonical_destination() {
    var components = CreateRuntime().Components;
    var position = components.Resolve<Position>();
    var velocity = components.Resolve<Velocity>();
    var health = components.Resolve<Health>();
    var registry = new ArchetypeRegistry(components);
    var source = registry.GetOrCreate([position.Id, velocity.Id, health.Id]);
    var planner = new TransitionPlanner(registry);
    var plan = planner.Remove(source, velocity);

    Assert.Same(plan, planner.Remove(source, velocity));
    Assert.Same(registry.GetOrCreate([position.Id, health.Id]), plan.Destination);
    AssertCopies(source, plan, [position, health]);
    Assert.False(plan.Destination.Contains(velocity.Id));
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void Tag_transition_changes_composition_without_copying_a_tag(bool remove) {
    var components = CreateRuntime().Components;
    var position = components.Resolve<Position>();
    var player = components.Resolve<Player>();
    var registry = new ArchetypeRegistry(components);
    var source = registry.GetOrCreate(remove ? [position.Id, player.Id] : [position.Id]);
    var planner = new TransitionPlanner(registry);
    var plan = remove ? planner.Remove(source, player) : planner.Add(source, player);

    Assert.Equal(!remove, plan.Destination.Contains(player.Id));
    AssertCopies(source, plan, [position]);
    Assert.Equal(source.Layout.Capacity, plan.Destination.Layout.Capacity);
    Assert.Equal(plan.Copies[0].SourceOffset, plan.Copies[0].DestinationOffset);
    Assert.NotSame(source, plan.Destination);
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void Empty_and_single_component_transitions_have_no_shared_data(bool tag) {
    var components = CreateRuntime().Components;
    var component = tag ? components.Resolve<Player>() : components.Resolve<Position>();
    var registry = new ArchetypeRegistry(components);
    var empty = registry.GetOrCreate([]);
    var planner = new TransitionPlanner(registry);
    var add = planner.Add(empty, component);
    var remove = planner.Remove(add.Destination, component);

    Assert.True(add.Copies.IsEmpty);
    Assert.True(remove.Copies.IsEmpty);
    Assert.Same(empty, remove.Destination);
    Assert.Equal(new[] { component.Id }, add.Destination.Signature.Ids.ToArray());
    Assert.Equal(2, registry.Count);
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void Duplicate_add_is_rejected_without_new_metadata(bool tag) {
    var components = CreateRuntime().Components;
    var component = tag ? components.Resolve<Player>() : components.Resolve<Position>();
    var registry = new ArchetypeRegistry(components);
    var source = registry.GetOrCreate([component.Id]);
    var planner = new TransitionPlanner(registry);

    Assert.Throws<InvalidOperationException>(() => planner.Add(source, component));
    Assert.Equal(1, registry.Count);
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void Absent_remove_is_rejected_without_new_metadata(bool tag) {
    var components = CreateRuntime().Components;
    var component = tag ? components.Resolve<Player>() : components.Resolve<Position>();
    var registry = new ArchetypeRegistry(components);
    var source = registry.GetOrCreate([]);
    var planner = new TransitionPlanner(registry);

    Assert.Throws<InvalidOperationException>(() => planner.Remove(source, component));
    Assert.Equal(1, registry.Count);
  }

  [Fact]
  public void Cache_keys_include_source_component_and_operation() {
    var components = CreateRuntime().Components;
    var position = components.Resolve<Position>();
    var velocity = components.Resolve<Velocity>();
    var health = components.Resolve<Health>();
    var registry = new ArchetypeRegistry(components);
    var empty = registry.GetOrCreate([]);
    var source = registry.GetOrCreate([position.Id]);
    var otherSource = registry.GetOrCreate([health.Id]);
    var planner = new TransitionPlanner(registry);
    var first = planner.Add(source, velocity);
    var otherId = planner.Add(source, health);
    var otherOrigin = planner.Add(otherSource, velocity);
    var addPosition = planner.Add(empty, position);
    var removePosition = planner.Remove(source, position);

    Assert.NotSame(first, otherId);
    Assert.NotSame(first, otherOrigin);
    Assert.NotSame(addPosition, removePosition);
    Assert.Same(first, planner.Add(source, velocity));
    Assert.Same(otherId, planner.Add(source, health));
    Assert.Same(otherOrigin, planner.Add(otherSource, velocity));
    Assert.Same(addPosition, planner.Add(empty, position));
    Assert.Same(removePosition, planner.Remove(source, position));
    Assert.Same(source, addPosition.Destination);
    Assert.Same(empty, removePosition.Destination);
  }

  [Fact]
  public void Plan_copies_are_immutable_and_independent_of_constructor_input() {
    var destination = new ArchetypeRegistry(CreateRuntime().Components).GetOrCreate([]);
    CopyOperation[] input = [new(64, 128, 12)];
    var plan = new TransitionPlan(destination, input);
    input[0] = new CopyOperation(0, 0, 0);
    var snapshot = plan.Copies.ToArray();
    snapshot[0] = new CopyOperation(1, 2, 3);

    Assert.Equal(new CopyOperation(1, 2, 3), snapshot[0]);
    Assert.Same(destination, plan.Destination);
    Assert.Equal(new CopyOperation(64, 128, 12), plan.Copies[0]);
  }

  [Fact]
  public void Copies_use_the_local_registry_even_when_registration_order_differs() {
    var components = new RuntimeBuilder().RegisterTag<Player>(nameof(Player))
      .RegisterComponent<Health>(nameof(Health)).RegisterComponent<Velocity>(nameof(Velocity))
      .RegisterComponent<Position>(nameof(Position)).Build().Components;
    var registry = new ArchetypeRegistry(components);
    var health = components.Resolve<Health>();
    var position = components.Resolve<Position>();
    var velocity = components.Resolve<Velocity>();
    var source = registry.GetOrCreate([position.Id, health.Id]);
    var plan = new TransitionPlanner(registry).Add(source, velocity);

    AssertCopies(source, plan, [health, position]);
    Assert.Equal(4, plan.Copies[0].Size);
    Assert.Equal(12, plan.Copies[1].Size);
  }

  [Fact]
  public void Source_from_another_registry_is_rejected_even_with_the_same_archetype_id() {
    var components = CreateRuntime().Components;
    var registry = new ArchetypeRegistry(components);
    var local = registry.GetOrCreate([]);
    var foreign = new ArchetypeRegistry(components).GetOrCreate([]);
    var component = components.Resolve<Position>();
    var planner = new TransitionPlanner(registry);
    var cached = planner.Add(local, component);

    Assert.Equal(local.Id, foreign.Id);
    Assert.Throws<ArgumentException>(() => planner.Add(foreign, component));
    Assert.Throws<ArgumentException>(() => planner.Remove(foreign, component));
    Assert.Same(cached, planner.Add(local, component));
    Assert.Equal(2, registry.Count);
  }

  [Theory]
  [InlineData(0)]
  [InlineData(1)]
  [InlineData(2)]
  [InlineData(3)]
  public void Invalid_or_inconsistent_component_metadata_is_rejected(int variation) {
    var components = CreateRuntime().Components;
    var component = components.Resolve<Position>();
    component = variation switch {
      0 => component with { Id = default },
      1 => component with { Id = new ComponentTypeId(99) },
      2 => component with { StorageSize = 4 },
      var _ => component with { IsTag = true }
    };
    var registry = new ArchetypeRegistry(components);
    var source = registry.GetOrCreate([]);
    var planner = new TransitionPlanner(registry);

    Assert.ThrowsAny<ArgumentException>(() => planner.Add(source, component));
    Assert.ThrowsAny<ArgumentException>(() => planner.Remove(source, component));
    Assert.Equal(1, registry.Count);
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void Transition_failure_retains_only_complete_metadata_and_retry_publishes_one_plan(bool remove) {
    var components = CreateRuntime().Components;
    var position = components.Resolve<Position>();
    var velocity = components.Resolve<Velocity>();
    var registry = new ArchetypeRegistry(components);
    var source = registry.GetOrCreate(remove ? [position.Id, velocity.Id] : [position.Id]);
    var faults = new PreparationFaults();
    var planner = new TransitionPlanner(registry, faults);

    for (var attempt = 0; attempt < 2; attempt++) {
      faults.Arm(PreparationStage.Transition);
      Assert.Throws<OutOfMemoryException>(() =>
      {
        if (remove) {
          planner.Remove(source, velocity);
        }
        else {
          planner.Add(source, velocity);
        }
      });
      Assert.Equal(2, registry.Count);
      Assert.Equal(remove, source.Contains(velocity.Id));
      Assert.All(registry.Archetypes, archetype => Assert.True(archetype.Layout.Capacity > 0));
    }

    var retry = remove ? planner.Remove(source, velocity) : planner.Add(source, velocity);
    Assert.Same(retry, remove ? planner.Remove(source, velocity) : planner.Add(source, velocity));
    AssertCopies(source, retry, [position]);
    Assert.Equal(!remove, retry.Destination.Contains(velocity.Id));
    Assert.Equal(2, registry.Count);
  }

  [Fact]
  public void Cached_plan_does_not_consume_a_preparation_failpoint() {
    var components = CreateRuntime().Components;
    var registry = new ArchetypeRegistry(components);
    var source = registry.GetOrCreate([]);
    var faults = new PreparationFaults();
    var planner = new TransitionPlanner(registry, faults);
    var position = components.Resolve<Position>();
    var cached = planner.Add(source, position);
    faults.Arm(PreparationStage.Transition);

    Assert.Same(cached, planner.Add(source, position));
    Assert.Throws<OutOfMemoryException>(() => planner.Add(source, components.Resolve<Velocity>()));
  }

  [Fact]
  public void Invalid_destination_layout_never_publishes_an_archetype_or_plan() {
    var components = CreateRuntime().Components;
    var registry = new ArchetypeRegistry(components);
    var source = registry.GetOrCreate([]);
    var planner = new TransitionPlanner(registry);

    for (var attempt = 0; attempt < 2; attempt++) {
      Assert.Throws<InvalidOperationException>(() => planner.Add(source, components.Resolve<Oversized>()));
      Assert.Equal(1, registry.Count);
    }

    var valid = planner.Add(source, components.Resolve<Position>());
    Assert.Equal(2, registry.Count);
    Assert.True(valid.Copies.IsEmpty);
  }

  [Fact]
  public void Archetype_failure_during_transition_can_be_retried_without_partial_publication() {
    var components = CreateRuntime().Components;
    var faults = new PreparationFaults();
    var registry = new ArchetypeRegistry(components, faults: faults);
    var source = registry.GetOrCreate([]);
    var planner = new TransitionPlanner(registry);
    var position = components.Resolve<Position>();
    faults.Arm(PreparationStage.Archetype);

    Assert.Throws<OutOfMemoryException>(() => planner.Add(source, position));
    Assert.Equal(1, registry.Count);
    var retry = planner.Add(source, position);
    Assert.Same(retry, planner.Add(source, position));
    Assert.Equal(2, registry.Count);
  }

  [Fact]
  public void Every_add_and_remove_merges_ordered_ids_and_copies_only_shared_data() {
    var components = CreateRuntime().Components;
    RegisteredComponent[] available = [
      components.Resolve<Position>(), components.Resolve<Velocity>(),
      components.Resolve<Health>(), components.Resolve<Player>(), components.Resolve<Constructed>()
    ];
    var registry = new ArchetypeRegistry(components);
    var planner = new TransitionPlanner(registry);

    for (var mask = 0; mask < 1 << available.Length; mask++) {
      var present = available.Where((_, index) => (mask & 1 << index) != 0).ToArray();
      var source = registry.GetOrCreate(present.Select(component => component.Id).ToArray());
      for (var index = 0; index < available.Length; index++) {
        var component = available[index];
        var remove = (mask & 1 << index) != 0;
        var plan = remove ? planner.Remove(source, component) : planner.Add(source, component);
        var expected = remove ? present.Where(item => item.Id != component.Id) : present.Append(component);
        Assert.Equal(expected.OrderBy(item => item.Id.Value).Select(item => item.Id).ToArray(),
          plan.Destination.Signature.Ids.ToArray());
        AssertCopies(source, plan,
          present.Where(item => !item.IsTag && (!remove || item.Id != component.Id)).ToArray());
        Assert.Same(plan, remove ? planner.Remove(source, component) : planner.Add(source, component));
      }
    }

    Assert.Equal(32, registry.Count);
  }

  private static void AssertCopies(Archetype source, TransitionPlan plan, ReadOnlySpan<RegisteredComponent> shared) {
    Assert.Equal(shared.Length, plan.Copies.Length);
    for (var index = 0; index < shared.Length; index++) {
      var component = shared[index];
      var copy = plan.Copies[index];
      Assert.Equal(source.Layout.GetColumn(component.Id).Offset, copy.SourceOffset);
      Assert.Equal(plan.Destination.Layout.GetColumn(component.Id).Offset, copy.DestinationOffset);
      Assert.Equal(component.StorageSize, copy.Size);
    }
  }
}

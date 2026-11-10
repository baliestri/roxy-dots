// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under zlib license.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using Roxy.Entities.Diagnostics;
using Roxy.Entities.Queries;
using Roxy.Entities.Registration;
using Roxy.Entities.Storage;
using Roxy.Entities.Tests.Fixtures;

namespace Roxy.Entities.Tests.Queries;

public sealed class QueryPublicationTests {
  [Fact]
  public void Failed_binding_preparation_never_publishes_partial_archetype() {
    var components = CreateRuntime().Components;
    var faults = new PreparationFaults();
    var queries = new QueryRegistry(components, faults);
    var archetypes = new ArchetypeRegistry(components, faults: faults, queries: queries);
    var position = components.Resolve<Position>().Id;
    var definition = QueryDefinition.Create(components, [position], [], false, [], []);
    var first = queries.Prepare(definition, archetypes.Archetypes);
    var second = queries.Prepare(definition, archetypes.Archetypes);
    faults.Arm(PreparationStage.QueryBinding, 2);
    Assert.Throws<OutOfMemoryException>(() => archetypes.GetOrCreate([position]));
    Assert.Equal(0, archetypes.Count);
    Assert.Empty(first.Bindings);
    Assert.Empty(second.Bindings);
    faults.Disarm();
    var published = archetypes.GetOrCreate([position]);
    Assert.Same(published, Assert.Single(first.Bindings).Archetype);
    Assert.Same(published, Assert.Single(second.Bindings).Archetype);
    queries.ValidateBindings(archetypes.Archetypes);
  }

  [Fact]
  public void Queries_before_and_after_archetypes_have_complete_incremental_bindings() {
    var components = CreateRuntime().Components;
    var queries = new QueryRegistry(components, new PreparationFaults());
    var archetypes = new ArchetypeRegistry(components, queries: queries);
    var position = components.Resolve<Position>().Id;
    var velocity = components.Resolve<Velocity>().Id;
    var health = components.Resolve<Health>().Id;
    var player = components.Resolve<Player>().Id;
    var everything = queries.Prepare(Definition(components), archetypes.Archetypes);
    var positions = queries.Prepare(Definition(components, [position]), archetypes.Archetypes);
    var players = queries.Prepare(Definition(components, [player]), archetypes.Archetypes);
    var noMatch = queries.Prepare(Definition(components, [health]), archetypes.Archetypes);
    var empty = archetypes.GetOrCreate([]);
    var movement = archetypes.GetOrCreate([position, velocity]);
    var tagged = archetypes.GetOrCreate([player, position]);
    var velocities = archetypes.GetOrCreate([velocity]);
    var later = queries.Prepare(Definition(components, [position]), archetypes.Archetypes);

    Assert.Equal(4, everything.Bindings.Count);
    Assert.Contains(everything.Bindings, binding => ReferenceEquals(empty, binding.Archetype));
    Assert.Equal(2, positions.Bindings.Count);
    Assert.Equal(positions.Bindings.Select(binding => binding.Archetype),
      later.Bindings.Select(binding => binding.Archetype));
    Assert.Same(tagged, Assert.Single(players.Bindings).Archetype);
    Assert.Empty(noMatch.Bindings);
    Assert.DoesNotContain(positions.Bindings, binding => ReferenceEquals(velocities, binding.Archetype));
    Assert.Same(movement, archetypes.GetOrCreate([velocity, position, position]));
    Assert.Equal(4, archetypes.Count);
    Assert.Equal(5, queries.Count);
    Assert.Equal(9, queries.BindingCount);
    queries.ValidateBindings(archetypes.Archetypes);
    foreach (var plan in new[] { everything, positions, players, noMatch, later }) queries.Validate(plan);
  }

  [Theory]
  [InlineData((int)PreparationStage.QueryBinding, 1)]
  [InlineData((int)PreparationStage.QueryBinding, 2)]
  [InlineData((int)PreparationStage.QueryPublication, 1)]
  [InlineData((int)PreparationStage.Archetype, 1)]
  public void Archetype_preparation_failures_do_not_publish_any_affected_binding(int stageValue, int occurrence) {
    var components = CreateRuntime().Components;
    var faults = new PreparationFaults();
    var queries = new QueryRegistry(components, faults);
    var archetypes = new ArchetypeRegistry(components, faults: faults, queries: queries);
    var position = components.Resolve<Position>().Id;
    var first = queries.Prepare(Definition(components, [position]), archetypes.Archetypes);
    var second = queries.Prepare(Definition(components), archetypes.Archetypes);
    var unaffected = queries.Prepare(Definition(components, [components.Resolve<Health>().Id]), archetypes.Archetypes);
    faults.Arm((PreparationStage)stageValue, occurrence);
    Assert.Throws<OutOfMemoryException>(() => archetypes.GetOrCreate([position]));
    Assert.Equal(0, archetypes.Count);
    Assert.Equal(3, queries.Count);
    Assert.Equal(0, queries.BindingCount);
    Assert.Empty(first.Bindings);
    Assert.Empty(second.Bindings);
    Assert.Empty(unaffected.Bindings);
    queries.ValidateBindings(archetypes.Archetypes);

    faults.Disarm();
    var published = archetypes.GetOrCreate([position]);
    Assert.Same(published, Assert.Single(first.Bindings).Archetype);
    Assert.Same(published, Assert.Single(second.Bindings).Archetype);
    Assert.Empty(unaffected.Bindings);
    Assert.Equal(2, queries.BindingCount);
    var growth = queries.GrowthEvents;
    Assert.Same(published, archetypes.GetOrCreate([position]));
    Assert.Equal(growth, queries.GrowthEvents);
    Assert.Equal(2, queries.BindingCount);
    queries.ValidateBindings(archetypes.Archetypes);
  }

  [Theory]
  [InlineData(1)]
  [InlineData(2)]
  public void Query_plan_failure_does_not_consume_a_plan_id(int occurrence) {
    var components = CreateRuntime().Components;
    var faults = new PreparationFaults();
    var queries = new QueryRegistry(components, faults);
    var archetypes = new ArchetypeRegistry(components, faults: faults, queries: queries);
    archetypes.GetOrCreate([]);
    var definition = Definition(components);
    faults.Arm(PreparationStage.QueryPlan, occurrence);
    if (occurrence == 2) {
      Assert.Equal(1, queries.Prepare(definition, archetypes.Archetypes).Id);
    }

    var growth = queries.GrowthEvents;
    Assert.Throws<OutOfMemoryException>(() => queries.Prepare(definition, archetypes.Archetypes));
    Assert.Equal(occurrence - 1, queries.Count);
    Assert.Equal(occurrence - 1, queries.BindingCount);
    Assert.Equal(growth, queries.GrowthEvents);
    queries.ValidateBindings(archetypes.Archetypes);
    faults.Disarm();
    Assert.Equal(occurrence, queries.Prepare(definition, archetypes.Archetypes).Id);
    Assert.Equal(occurrence, queries.Count);
    queries.ValidateBindings(archetypes.Archetypes);
  }

  [Theory]
  [InlineData((int)PreparationStage.QueryBinding, 1)]
  [InlineData((int)PreparationStage.QueryBinding, 2)]
  [InlineData((int)PreparationStage.QueryPublication, 1)]
  public void New_query_is_not_registered_until_all_existing_archetypes_are_bound(int stageValue, int occurrence) {
    var components = CreateRuntime().Components;
    var faults = new PreparationFaults();
    var queries = new QueryRegistry(components, faults);
    var archetypes = new ArchetypeRegistry(components, faults: faults, queries: queries);
    archetypes.GetOrCreate([]);
    archetypes.GetOrCreate([components.Resolve<Position>().Id]);
    var definition = Definition(components);
    faults.Arm((PreparationStage)stageValue, occurrence);
    Assert.Throws<OutOfMemoryException>(() => queries.Prepare(definition, archetypes.Archetypes));
    Assert.Equal(0, queries.Count);
    Assert.Equal(0, queries.BindingCount);
    queries.ValidateBindings(archetypes.Archetypes);
    faults.Disarm();
    var plan = queries.Prepare(definition, archetypes.Archetypes);
    Assert.Equal(1, plan.Id);
    Assert.Equal(2, plan.Bindings.Count);
    Assert.Equal(2, queries.BindingCount);
    queries.ValidateBindings(archetypes.Archetypes);
  }

  [Fact]
  public void Growth_counts_real_list_capacity_increases_including_retained_failed_preparation() {
    var components = CreateRuntime().Components;
    var faults = new PreparationFaults();
    var queries = new QueryRegistry(components, faults);
    var archetypes = new ArchetypeRegistry(components, faults: faults, queries: queries);
    var definition = Definition(components);
    var first = queries.Prepare(definition, archetypes.Archetypes);
    var second = queries.Prepare(definition, archetypes.Archetypes);
    Assert.Equal(1L, queries.GrowthEvents);
    faults.Arm(PreparationStage.QueryBinding, 2);
    Assert.Throws<OutOfMemoryException>(() => archetypes.GetOrCreate([]));
    Assert.Equal(2L, queries.GrowthEvents);
    Assert.Empty(first.Bindings);
    Assert.Empty(second.Bindings);
    faults.Disarm();
    archetypes.GetOrCreate([]);
    Assert.Equal(3L, queries.GrowthEvents);
    var position = components.Resolve<Position>().Id;
    archetypes.GetOrCreate([position]);
    Assert.Equal(3L, queries.GrowthEvents);
    Assert.Equal(4, queries.BindingCount);
    Assert.Throws<ArgumentOutOfRangeException>(() => first.EnsureBindingCapacity(-1));
    first.EnsureBindingCapacity(2);
    Assert.Equal(3L, queries.GrowthEvents);
    first.EnsureBindingCapacity(16);
    Assert.Equal(4L, queries.GrowthEvents);
    queries.ValidateBindings(archetypes.Archetypes);
  }

  [Fact]
  public void Failed_query_publication_keeps_registry_capacity_but_not_the_private_plan() {
    var components = CreateRuntime().Components;
    var faults = new PreparationFaults();
    var queries = new QueryRegistry(components, faults);
    var archetypes = new ArchetypeRegistry(components, faults: faults, queries: queries);
    archetypes.GetOrCreate([]);
    faults.Arm(PreparationStage.QueryPublication);
    Assert.Throws<OutOfMemoryException>(() => queries.Prepare(Definition(components), archetypes.Archetypes));
    Assert.Equal(2L, queries.GrowthEvents);
    Assert.Equal(0, queries.Count);
    Assert.Equal(0, queries.BindingCount);
    faults.Disarm();
    queries.Prepare(Definition(components), archetypes.Archetypes);
    Assert.Equal(3L, queries.GrowthEvents);
    Assert.Equal(1, queries.BindingCount);
    queries.ValidateBindings(archetypes.Archetypes);
  }

  [Fact]
  public void Binding_columns_have_exact_layout_and_only_declared_permissions() {
    var components = CreateRuntime().Components;
    var queries = new QueryRegistry(components, new PreparationFaults());
    var archetypes = new ArchetypeRegistry(components, queries: queries);
    var position = components.Resolve<Position>().Id;
    var velocity = components.Resolve<Velocity>().Id;
    var health = components.Resolve<Health>().Id;
    var player = components.Resolve<Player>().Id;
    var archetype = archetypes.GetOrCreate([position, velocity, health, player]);
    var definition = QueryDefinition.Create(components, [health, player], [], false, [],
      [new QueryAccessEntry(velocity, QueryAccessMode.Write), new QueryAccessEntry(position, QueryAccessMode.Read)]);
    var binding = Assert.Single(queries.Prepare(definition, archetypes.Archetypes).Bindings);
    Assert.Equal(2, binding.Columns.Length);
    Assert.Equal(position, binding.Columns[0].Id);
    Assert.Equal(velocity, binding.Columns[1].Id);
    Assert.Equal(archetype.Layout.GetColumn(position), binding.GetColumn(position, QueryAccessMode.Read));
    Assert.Equal(archetype.Layout.GetColumn(velocity), binding.GetColumn(velocity, QueryAccessMode.Read));
    Assert.Equal(archetype.Layout.GetColumn(velocity), binding.GetColumn(velocity, QueryAccessMode.Write));
    Assert.Throws<InvalidOperationException>(() => binding.GetColumn(position, QueryAccessMode.Write));
    foreach (var id in new[] { health, player, components.Resolve<Constructed>().Id, default(ComponentTypeId) }) {
      Assert.Throws<InvalidOperationException>(() => binding.GetColumn(id, QueryAccessMode.Read));
      Assert.Throws<InvalidOperationException>(() => binding.GetColumn(id, QueryAccessMode.Write));
    }

    Assert.Throws<ArgumentOutOfRangeException>(() => binding.GetColumn(position, (QueryAccessMode)99));
    var filters = Assert.Single(queries.Prepare(Definition(components, [position]), archetypes.Archetypes).Bindings);
    Assert.Empty(filters.Columns.ToArray());
    Assert.Throws<InvalidOperationException>(() => filters.GetColumn(position, QueryAccessMode.Read));
    queries.ValidateBindings(archetypes.Archetypes);
  }

  [Fact]
  public void Definitions_and_plans_are_owned_by_registry_identity_even_when_ids_coincide() {
    var components = CreateRuntime().Components;
    var otherComponents = CreateRuntime().Components;
    var queries = new QueryRegistry(components, new PreparationFaults());
    var otherQueries = new QueryRegistry(components, new PreparationFaults());
    var foreignQueries = new QueryRegistry(otherComponents, new PreparationFaults());
    var definition = Definition(components);
    var foreignDefinition = Definition(otherComponents);
    Assert.Equal(components.Resolve<Position>().Id, otherComponents.Resolve<Position>().Id);
    Assert.Throws<ArgumentException>(() => queries.Prepare(foreignDefinition, []));
    Assert.Equal(0, queries.Count);
    Assert.Equal(0L, queries.GrowthEvents);
    var plan = queries.Prepare(definition, []);
    var otherPlan = otherQueries.Prepare(definition, []);
    var foreignPlan = foreignQueries.Prepare(foreignDefinition, []);
    Assert.Equal(plan.Id, otherPlan.Id);
    Assert.Equal(plan.Id, foreignPlan.Id);
    queries.Validate(plan);
    Assert.Throws<ArgumentException>(() => queries.Validate(otherPlan));
    Assert.Throws<ArgumentException>(() => queries.Validate(foreignPlan));
    Assert.Throws<ArgumentNullException>(() => queries.Validate(null!));
    Assert.Throws<ArgumentNullException>(() => queries.Prepare(null!, []));
  }

  [Theory]
  [InlineData((int)PreparationStage.Transition)]
  [InlineData((int)PreparationStage.NativePayload)]
  public void Later_migration_failure_retains_archetype_already_known_to_all_queries(int stageValue) {
    var runtime = CreateRuntime();
    var allocator = new TrackingNativeAllocator();
    var faults = new PreparationFaults();
    using (var world = runtime.CreateWorld(allocator, faults)) {
      var entity = world.Create();
      world.Add(entity, new Health(73));
      var position = runtime.Components.Resolve<Position>().Id;
      var first = world.PrepareQuery(Definition(runtime.Components, [position]));
      var second = world.PrepareQuery(QueryDefinition.Create(runtime.Components, [], [], false, [],
        [new QueryAccessEntry(position, QueryAccessMode.Read)]));
      var all = world.PrepareQuery(Definition(runtime.Components));
      var noMatch = world.PrepareQuery(Definition(runtime.Components, [runtime.Components.Resolve<Velocity>().Id]));
      var location = world.RequireLocation(entity);
      var blocks = allocator.ActiveBlocks;
      faults.Arm((PreparationStage)stageValue);
      Assert.Throws<OutOfMemoryException>(() => world.Add<Position>(entity));
      faults.Disarm();
      Assert.Equal(location, world.RequireLocation(entity));
      Assert.Equal(blocks, allocator.ActiveBlocks);
      Assert.Equal(3, world.GetStatistics().ArchetypeCount);
      var retained = Assert.Single(first.Bindings).Archetype;
      Assert.Empty(retained.Chunks);
      Assert.Same(retained, Assert.Single(second.Bindings).Archetype);
      Assert.Contains(all.Bindings, binding => ReferenceEquals(binding.Archetype, retained));
      Assert.Empty(noMatch.Bindings);
      Assert.Equal(retained.Layout.GetColumn(position), second.Bindings[0].GetColumn(position, QueryAccessMode.Read));
      using (var read = world.Read()) {
        Assert.Equal(73, read.Get<Health>(entity).Value);
        Assert.False(read.Has<Position>(entity));
      }

      world.ValidateInvariants();
      var later = world.PrepareQuery(Definition(runtime.Components, [position]));
      Assert.Same(retained, Assert.Single(later.Bindings).Archetype);
      world.Add<Position>(entity);
      Assert.Single(retained.Chunks);
      Assert.Single(first.Bindings);
      world.ValidateInvariants();
    }

    Assert.Equal(0, allocator.ActiveBlocks);
    Assert.Equal(allocator.AllocateCalls, allocator.FreeCalls);
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void World_prepare_conflicts_with_existing_borrows_and_does_not_publish(bool write) {
    var runtime = CreateRuntime();
    using var world = runtime.CreateWorld();
    var definition = Definition(runtime.Components);
    if (write) {
      using var access = world.Write();
      Assert.Throws<InvalidOperationException>(() => world.PrepareQuery(definition));
    }
    else {
      using var access = world.Read();
      Assert.Throws<InvalidOperationException>(() => world.PrepareQuery(definition));
    }

    var plan = world.PrepareQuery(definition);
    Assert.Equal(1, plan.Id);
    Assert.Empty(Assert.Single(plan.Bindings).Archetype.Signature.Ids.ToArray());
    world.Create();
  }

  [Theory]
  [InlineData((int)PreparationStage.QueryPlan)]
  [InlineData((int)PreparationStage.QueryBinding)]
  [InlineData((int)PreparationStage.QueryPublication)]
  public void World_prepare_releases_structural_lease_after_each_preparation_failure(int stageValue) {
    var runtime = CreateRuntime();
    var allocator = new TrackingNativeAllocator();
    var faults = new PreparationFaults();
    using (var world = runtime.CreateWorld(allocator, faults)) {
      var definition = Definition(runtime.Components);
      var entity = world.Create();
      faults.Arm((PreparationStage)stageValue);
      Assert.Throws<OutOfMemoryException>(() => world.PrepareQuery(definition));
      faults.Disarm();
      using (var read = world.Read()) {
        Assert.False(read.Has<Health>(entity));
      }

      Assert.Equal(1, world.PrepareQuery(definition).Id);
      world.Create();
      world.ValidateInvariants();
    }

    Assert.Equal(0, allocator.ActiveBlocks);
  }

  [Fact]
  [SuppressMessage("ReSharper", "DisposeOnUsingVariable",
    Justification =
      "Early disposal tests the disposed World guard; using still guarantees cleanup if an assertion fails.")]
  public void World_prepare_releases_lease_on_invalid_definition_and_rejects_disposed_world() {
    var runtime = CreateRuntime();
    using var world = runtime.CreateWorld();
    Assert.Throws<ArgumentException>(() => world.PrepareQuery(Definition(CreateRuntime().Components)));
    Assert.Throws<ArgumentNullException>(() => world.PrepareQuery(null!));
    var plan = world.PrepareQuery(Definition(runtime.Components));
    Assert.Equal(1, plan.Id);
    using (world.Read()) { }

    world.Dispose();
    Assert.Throws<ObjectDisposedException>(() => world.PrepareQuery(Definition(runtime.Components)));
  }

  [Theory]
  [InlineData((int)PreparationStage.Archetype)]
  [InlineData((int)PreparationStage.QueryPublication)]
  public void World_constructor_uses_shared_faults_before_empty_archetype_publication(int stageValue) {
    var allocator = new TrackingNativeAllocator();
    var faults = new PreparationFaults();
    faults.Arm((PreparationStage)stageValue);
    Assert.Throws<OutOfMemoryException>(() => CreateRuntime().CreateWorld(allocator, faults));
    Assert.Equal(0, allocator.ActiveBlocks);
    Assert.Equal(0, allocator.AllocateCalls);
  }

  [Theory]
  [InlineData(0, "Query binding is missing a matching archetype.")]
  [InlineData(1, "Query binding has an unpublished, duplicate or incompatible archetype.")]
  [InlineData(2, "Query binding has an unpublished, duplicate or incompatible archetype.")]
  [InlineData(3, "Query binding has an unpublished, duplicate or incompatible archetype.")]
  [InlineData(4, "Query binding has incorrect column authorization or layout.")]
  [InlineData(5, "Query binding has incorrect column permissions.")]
  [InlineData(6, "Published query binding count is inconsistent.")]
  public void
    Binding_validation_rejects_missing_duplicate_foreign_incompatible_or_unauthorized_bindings(int corruption,
      string expectedMessage) {
    var components = CreateRuntime().Components;
    var queries = new QueryRegistry(components, new PreparationFaults());
    var archetypes = new ArchetypeRegistry(components, queries: queries);
    var position = components.Resolve<Position>().Id;
    var archetype = archetypes.GetOrCreate([position]);
    var definition = QueryDefinition.Create(components, [], [], false, [],
      [new QueryAccessEntry(position, QueryAccessMode.Read)]);
    if (corruption == 0) {
      queries.Prepare(definition, []);
    }
    else {
      var plan = queries.Prepare(definition, corruption == 1 ? archetypes.Archetypes : []);
      QueryArchetypeBinding binding;
      switch (corruption) {
        case 1:
          binding = plan.Bindings[0];
          break;
        case 2:
          var foreign = new ArchetypeRegistry(components).GetOrCreate([position]);
          binding = new QueryArchetypeBinding(foreign, definition.Access);
          break;
        case 3:
          var empty = archetypes.GetOrCreate([]);
          binding = new QueryArchetypeBinding(empty, Definition(components).Access);
          break;
        case 4:
          var write = QueryDefinition.Create(components, [], [], false, [],
            [new QueryAccessEntry(position, QueryAccessMode.Write)]);
          binding = new QueryArchetypeBinding(archetype, write.Access);
          break;
        case 5:
          binding = new QueryArchetypeBinding(archetype, Definition(components).Access);
          break;
        case 6:
          binding = new QueryArchetypeBinding(archetype, definition.Access);
          break;
        default:
          throw new ArgumentOutOfRangeException(nameof(corruption));
      }

      plan.EnsureBindingCapacity(plan.Bindings.Count + 1);
      plan.PublishBinding(binding);
    }

    var exception = Assert.Throws<InvalidOperationException>(() => queries.ValidateBindings(archetypes.Archetypes));
    Assert.Equal(expectedMessage, exception.Message);
  }

  private static QueryDefinition Definition(ComponentRegistry components, ComponentTypeId[]? all = null)
    => QueryDefinition.Create(components, all ?? [], [], false, [], []);
}

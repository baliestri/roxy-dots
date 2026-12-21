// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Queries;
using Roxy.Entities.Registration;
using Roxy.Entities.Storage;

namespace Roxy.Entities.Tests.Queries;

public sealed class QueryDefinitionTests {
  [Fact]
  public void Required_access_selects_its_component_and_conflicts_with_none() {
    var registry = CreateRuntime().Components;
    var position = registry.Resolve<Position>().Id;
    var velocity = registry.Resolve<Velocity>().Id;
    var definition = QueryDefinition.Create(registry, [], [], false, [],
      [new QueryAccessEntry(position, QueryAccessMode.Read)]);
    Assert.True(QueryMatcher.Matches(ArchetypeSignature.Create([position]), definition.Selector));
    Assert.False(QueryMatcher.Matches(ArchetypeSignature.Create([velocity]), definition.Selector));
    Assert.Throws<ArgumentException>(() => QueryDefinition.Create(registry, [], [], false, [position],
      [new QueryAccessEntry(position, QueryAccessMode.Read)]));
  }

  [Fact]
  public void Empty_query_selects_empty_and_nonempty_compositions_without_granting_access() {
    var registry = new RuntimeBuilder().Build().Components;
    var definition = QueryDefinition.Create(registry, [], [], false, [], []);

    Assert.Same(registry, definition.Components);
    Assert.True(definition.Selector.All.IsEmpty);
    Assert.True(definition.Selector.Any.IsEmpty);
    Assert.True(definition.Selector.None.IsEmpty);
    Assert.False(definition.Selector.HasAny);
    Assert.True(definition.Access.Entries.IsEmpty);
    Assert.False(definition.Access.HasWrites);
    Assert.True(QueryMatcher.Matches(ArchetypeSignature.Create([]), definition.Selector));

    var populated = CreateRuntime().Components;
    var filtersOnly = QueryDefinition.Create(populated, [populated.Resolve<Position>().Id], [], false, [], []);
    Assert.True(filtersOnly.Access.Entries.IsEmpty);
    var unrestricted = QueryDefinition.Create(populated, [], [], false, [], []);
    Assert.True(QueryMatcher.Matches(ArchetypeSignature.Create([populated.Resolve<Player>().Id]),
      unrestricted.Selector));
  }

  [Fact]
  public void Explicit_any_requires_an_alternative_but_absent_any_does_not_restrict() {
    var registry = CreateRuntime().Components;
    var position = registry.Resolve<Position>().Id;
    var velocity = registry.Resolve<Velocity>().Id;

    Assert.Throws<ArgumentException>(() => QueryDefinition.Create(registry, [], [], true, [], []));
    var absent = QueryDefinition.Create(registry, [], [position], false, [position], []);
    Assert.False(absent.Selector.HasAny);
    Assert.True(QueryMatcher.Matches(ArchetypeSignature.Create([]), absent.Selector));
    Assert.True(QueryMatcher.Matches(ArchetypeSignature.Create([velocity]), absent.Selector));
    Assert.False(QueryMatcher.Matches(ArchetypeSignature.Create([position]), absent.Selector));

    var present = QueryDefinition.Create(registry, [], [position, velocity], true, [], []);
    Assert.True(present.Selector.HasAny);
    Assert.False(QueryMatcher.Matches(ArchetypeSignature.Create([]), present.Selector));
    Assert.True(QueryMatcher.Matches(ArchetypeSignature.Create([position]), present.Selector));
    Assert.True(QueryMatcher.Matches(ArchetypeSignature.Create([velocity]), present.Selector));
  }

  [Fact]
  public void Any_can_overlap_all_or_none_without_losing_its_intersection_semantics() {
    var registry = CreateRuntime().Components;
    var position = registry.Resolve<Position>().Id;
    var velocity = registry.Resolve<Velocity>().Id;
    var health = registry.Resolve<Health>().Id;
    var overlappingAll = QueryDefinition.Create(registry, [position], [position, velocity], true, [], []);
    Assert.True(QueryMatcher.Matches(ArchetypeSignature.Create([position]), overlappingAll.Selector));
    Assert.False(QueryMatcher.Matches(ArchetypeSignature.Create([velocity]), overlappingAll.Selector));

    var overlappingNone = QueryDefinition.Create(registry, [health], [position, velocity], true, [position], []);
    Assert.True(QueryMatcher.Matches(ArchetypeSignature.Create([health, velocity]), overlappingNone.Selector));
    Assert.False(QueryMatcher.Matches(ArchetypeSignature.Create([health]), overlappingNone.Selector));
    Assert.False(QueryMatcher.Matches(ArchetypeSignature.Create([health, position, velocity]),
      overlappingNone.Selector));
    Assert.Throws<ArgumentException>(() => QueryDefinition.Create(registry, [], [position, velocity], true,
      [velocity, health, position], []));
    Assert.Throws<ArgumentException>(() => QueryDefinition.Create(registry, [position], [], false, [position], []));
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void Required_access_is_canonical_and_cannot_be_excluded(bool write) {
    var registry = CreateRuntime().Components;
    var position = registry.Resolve<Position>().Id;
    var velocity = registry.Resolve<Velocity>().Id;
    var mode = write ? QueryAccessMode.Write : QueryAccessMode.Read;
    QueryAccessEntry[] entries = [new(velocity, mode), new(position, mode), new(velocity, mode)];
    var definition = QueryDefinition.Create(registry, [position, position], [], false, [], entries);

    Assert.Equal(new[] { position, velocity }, definition.Selector.All.ToArray());
    Assert.Equal(new QueryAccessEntry[] { new(position, mode), new(velocity, mode) },
      definition.Access.Entries.ToArray());
    Assert.Equal(write, definition.Access.HasWrites);
    Assert.False(QueryMatcher.Matches(ArchetypeSignature.Create([position]), definition.Selector));
    Assert.True(QueryMatcher.Matches(ArchetypeSignature.Create([velocity, position]), definition.Selector));
    Assert.Throws<ArgumentException>(() => QueryDefinition.Create(registry, [], [], false, [velocity], entries));
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void Mixed_modes_for_the_same_component_are_rejected_in_either_order(bool writeFirst) {
    var registry = CreateRuntime().Components;
    var position = registry.Resolve<Position>().Id;
    var velocity = registry.Resolve<Velocity>().Id;
    var first = writeFirst ? QueryAccessMode.Write : QueryAccessMode.Read;
    var second = writeFirst ? QueryAccessMode.Read : QueryAccessMode.Write;

    Assert.Throws<ArgumentException>(() => QueryDefinition.Create(registry, [], [], false, [],
    [
      new QueryAccessEntry(position, first), new QueryAccessEntry(velocity, QueryAccessMode.Read),
      new QueryAccessEntry(position, first), new QueryAccessEntry(position, second)
    ]));
  }

  [Fact]
  public void Tags_are_valid_in_each_filter_but_never_as_data_access() {
    var registry = CreateRuntime().Components;
    var player = registry.Resolve<Player>().Id;
    var tagged = ArchetypeSignature.Create([player]);
    var empty = ArchetypeSignature.Create([]);
    var all = QueryDefinition.Create(registry, [player], [], false, [], []);
    var any = QueryDefinition.Create(registry, [], [player], true, [], []);
    var none = QueryDefinition.Create(registry, [], [], false, [player], []);

    Assert.True(QueryMatcher.Matches(tagged, all.Selector));
    Assert.True(QueryMatcher.Matches(tagged, any.Selector));
    Assert.False(QueryMatcher.Matches(tagged, none.Selector));
    Assert.False(QueryMatcher.Matches(empty, all.Selector));
    Assert.False(QueryMatcher.Matches(empty, any.Selector));
    Assert.True(QueryMatcher.Matches(empty, none.Selector));
    Assert.Throws<ArgumentException>(() => QueryDefinition.Create(registry, [], [], false, [],
      [new QueryAccessEntry(player, QueryAccessMode.Read)]));
    Assert.Throws<ArgumentException>(() => QueryDefinition.Create(registry, [], [], false, [],
      [new QueryAccessEntry(player, QueryAccessMode.Write)]));
  }

  [Theory]
  [InlineData(0)]
  [InlineData(-1)]
  [InlineData(7)]
  [InlineData(int.MaxValue)]
  public void Every_input_rejects_invalid_or_unregistered_ids(int value) {
    var registry = CreateRuntime().Components;
    var invalid = new ComponentTypeId(value);

    Assert.Throws<ArgumentOutOfRangeException>(() => QueryDefinition.Create(registry, [invalid], [], false, [], []));
    Assert.Throws<ArgumentOutOfRangeException>(() => QueryDefinition.Create(registry, [], [invalid], true, [], []));
    Assert.Throws<ArgumentOutOfRangeException>(() => QueryDefinition.Create(registry, [], [invalid], false, [], []));
    Assert.Throws<ArgumentOutOfRangeException>(() => QueryDefinition.Create(registry, [], [], false, [invalid], []));
    Assert.Throws<ArgumentOutOfRangeException>(() => QueryDefinition.Create(registry, [], [], false, [],
      [new QueryAccessEntry(invalid, QueryAccessMode.Read)]));
    Assert.Throws<ArgumentOutOfRangeException>(() => QueryDefinition.Create(registry, [], [], false, [],
      [new QueryAccessEntry(invalid, QueryAccessMode.Write)]));
  }

  [Theory]
  [InlineData(-1)]
  [InlineData(2)]
  [InlineData(int.MaxValue)]
  public void Unknown_access_modes_are_rejected(int value) {
    var registry = CreateRuntime().Components;
    Assert.Throws<ArgumentOutOfRangeException>(() => QueryDefinition.Create(registry, [], [], false, [],
      [new QueryAccessEntry(registry.Resolve<Position>().Id, (QueryAccessMode)value)]));
  }

  [Fact]
  public void Definition_requires_and_retains_the_exact_registry_not_just_matching_numeric_ids() {
    var first = CreateRuntime().Components;
    var second = new RuntimeBuilder().RegisterTag<Player>(nameof(Player))
      .RegisterComponent<Position>(nameof(Position)).Build().Components;
    var position = first.Resolve<Position>().Id;
    Assert.Equal(position, second.Resolve<Player>().Id);
    var definition =
      QueryDefinition.Create(first, [], [], false, [], [new QueryAccessEntry(position, QueryAccessMode.Read)]);

    Assert.Same(first, definition.Components);
    Assert.NotSame(second, definition.Components);
    Assert.Throws<ArgumentException>(() => QueryDefinition.Create(second, [], [], false, [],
      [new QueryAccessEntry(position, QueryAccessMode.Read)]));
    Assert.Throws<ArgumentOutOfRangeException>(() => QueryDefinition.Create(second, [], [], false, [],
      [new QueryAccessEntry(first.Resolve<Health>().Id, QueryAccessMode.Read)]));
    Assert.False(second.Contains<Health>());
    Assert.Throws<ArgumentNullException>(() => QueryDefinition.Create(null!, [], [], false, [], []));

    var local = QueryDefinition.Create(second, [], [], false, [],
      [new QueryAccessEntry(second.Resolve<Position>().Id, QueryAccessMode.Write)]);
    Assert.Same(second, local.Components);
    Assert.Equal(new[] { second.Resolve<Position>().Id }, local.Selector.All.ToArray());
    Assert.True(local.Access.HasWrites);
  }

  [Fact]
  public void Canonicalization_owns_every_input_without_mutating_it_or_exposing_writable_arrays() {
    var registry = CreateRuntime().Components;
    var position = registry.Resolve<Position>().Id;
    var velocity = registry.Resolve<Velocity>().Id;
    var health = registry.Resolve<Health>().Id;
    var player = registry.Resolve<Player>().Id;
    ComponentTypeId[] all = [velocity, position, velocity, position];
    ComponentTypeId[] any = [player, velocity, player, position];
    ComponentTypeId[] none = [health, health];
    QueryAccessEntry[] access = [
      new(velocity, QueryAccessMode.Write), new(position, QueryAccessMode.Read),
      new(velocity, QueryAccessMode.Write)
    ];
    var definition = QueryDefinition.Create(registry, all, any, true, none, access);

    Assert.Equal(new[] { velocity, position, velocity, position }, all);
    Assert.Equal(new[] { player, velocity, player, position }, any);
    Assert.Equal(new[] { health, health }, none);
    Assert.Equal(new QueryAccessEntry[] {
      new(velocity, QueryAccessMode.Write), new(position, QueryAccessMode.Read),
      new(velocity, QueryAccessMode.Write)
    }, access);
    Array.Fill(all, health);
    Array.Fill(any, health);
    Array.Fill(none, position);
    Array.Fill(access, new QueryAccessEntry(health, QueryAccessMode.Read));
    var allCopy = definition.Selector.All.ToArray();
    var anyCopy = definition.Selector.Any.ToArray();
    var noneCopy = definition.Selector.None.ToArray();
    var accessCopy = definition.Access.Entries.ToArray();
    Array.Clear(allCopy);
    Array.Clear(anyCopy);
    Array.Clear(noneCopy);
    Array.Clear(accessCopy);

    Assert.Equal(default, allCopy[0]);
    Assert.Equal(default, anyCopy[0]);
    Assert.Equal(default, noneCopy[0]);
    Assert.Equal(default, accessCopy[0]);
    Assert.Equal(new[] { position, velocity }, definition.Selector.All.ToArray());
    Assert.Equal(new[] { position, velocity, player }, definition.Selector.Any.ToArray());
    Assert.Equal(new[] { health }, definition.Selector.None.ToArray());
    Assert.Equal(new QueryAccessEntry[] { new(position, QueryAccessMode.Read), new(velocity, QueryAccessMode.Write) },
      definition.Access.Entries.ToArray());
    Assert.True(definition.Access.HasWrites);
    Assert.True(QueryMatcher.Matches(ArchetypeSignature.Create([position, velocity]), definition.Selector));
  }

  [Fact]
  public void Ordered_matching_agrees_with_independent_sets_for_all_four_component_compositions() {
    var registry = CreateRuntime().Components;
    ComponentTypeId[] ids = [
      registry.Resolve<Position>().Id, registry.Resolve<Velocity>().Id,
      registry.Resolve<Health>().Id, registry.Resolve<Player>().Id
    ];
    QueryAccessEntry[][] accesses = [
      [], [new QueryAccessEntry(ids[0], QueryAccessMode.Read)], [new QueryAccessEntry(ids[1], QueryAccessMode.Write)],
      [new QueryAccessEntry(ids[2], QueryAccessMode.Write), new QueryAccessEntry(ids[0], QueryAccessMode.Read)]
    ];
    var checkedDefinitions = 0;
    foreach (var access in accesses)
      for (var allMask = 0; allMask < 16; allMask++) {
        var all = IdsForMask(ids, allMask);
        var required = new HashSet<ComponentTypeId>(all);
        foreach (var entry in access) required.Add(entry.Id);
        for (var anyMask = 0; anyMask < 16; anyMask++) {
          var any = IdsForMask(ids, anyMask);
          var alternatives = new HashSet<ComponentTypeId>(any);
          var hasAny = anyMask != 0;
          for (var noneMask = 0; noneMask < 16; noneMask++) {
            var none = IdsForMask(ids, noneMask);
            var excluded = new HashSet<ComponentTypeId>(none);
            if (required.Overlaps(excluded) ||
                hasAny && alternatives.IsSubsetOf(excluded)) {
              continue;
            }

            var definition = QueryDefinition.Create(registry, all, any, hasAny, none, access);
            checkedDefinitions++;
            for (var compositionMask = 0; compositionMask < 16; compositionMask++) {
              var composition = IdsForMask(ids, compositionMask);
              var present = new HashSet<ComponentTypeId>(composition);
              var expected = required.IsSubsetOf(present) && (!hasAny || alternatives.Overlaps(present))
                                                          && !excluded.Overlaps(present);
              var actual = QueryMatcher.Matches(ArchetypeSignature.Create(composition), definition.Selector);
              Assert.True(expected == actual,
                $"All={allMask}, Any={anyMask}, None={noneMask}, composition={compositionMask}, access={access.Length}");
            }
          }
        }
      }

    Assert.True(checkedDefinitions > 1000);
  }

  private static ComponentTypeId[] IdsForMask(ComponentTypeId[] ids, int mask) {
    var result = new List<ComponentTypeId>();
    for (var index = ids.Length - 1; index >= 0; index--)
      if ((mask & 1 << index) != 0) {
        result.Add(ids[index]);
        result.Add(ids[index]);
      }

    return result.ToArray();
  }
}

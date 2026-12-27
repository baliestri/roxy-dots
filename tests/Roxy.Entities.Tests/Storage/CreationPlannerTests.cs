// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Registration;
using Roxy.Entities.Storage;

namespace Roxy.Entities.Tests.Storage;

public sealed class CreationPlannerTests {
  [Fact]
  public void A_known_set_is_found_again_with_its_plan() {
    var (planner, registry, components) = Create();
    var set = Extend(planner, components.Resolve<Health>().Id, components.Resolve<Position>().Id);
    var plan = planner.Prepare(set);

    Assert.Same(set, Extend(planner, components.Resolve<Health>().Id, components.Resolve<Position>().Id));
    Assert.Same(plan, planner.Prepare(set));
    // The parts of the set have no archetype of their own.
    Assert.Equal(1, registry.Count);
  }

  [Fact]
  public void Sets_that_share_a_beginning_keep_their_own_plans() {
    var (planner, registry, components) = Create();
    var health = components.Resolve<Health>().Id;
    var moving = Extend(planner, health, components.Resolve<Velocity>().Id);
    var player = Extend(planner, health, components.Resolve<Player>().Id);

    Assert.NotSame(planner.Prepare(moving).Destination, planner.Prepare(player).Destination);
    Assert.Same(moving, Extend(planner, health, components.Resolve<Velocity>().Id));
    Assert.Same(player, Extend(planner, health, components.Resolve<Player>().Id));
    Assert.Equal(2, registry.Count);
  }

  [Fact]
  public void The_order_of_a_set_changes_its_columns_and_not_its_archetype() {
    var (planner, _, components) = Create();
    var health = components.Resolve<Health>().Id;
    var player = components.Resolve<Player>().Id;
    var position = components.Resolve<Position>().Id;
    var first = planner.Prepare(Extend(planner, health, player, position));
    var second = planner.Prepare(Extend(planner, position, health, player));

    Assert.Same(first.Destination, second.Destination);
    Assert.Equal([first.Columns[2], first.Columns[0], first.Columns[1]], second.Columns.ToArray());
    var layout = first.Destination.Layout.GetColumn(health);
    Assert.Equal(new CreationPlan.Column(layout.Offset, layout.ElementSize), first.Columns[0]);
    Assert.Equal(0, first.Columns[1].Size);
  }

  [Fact]
  public void A_component_is_accepted_once() {
    var (planner, _, components) = Create();
    var health = components.Resolve<Health>().Id;
    var set = Extend(planner, health, components.Resolve<Position>().Id);
    Assert.Null(planner.Extend(set, health));
    Assert.Null(planner.Extend(set, components.Resolve<Position>().Id));
  }

  private static (CreationPlanner Planner, ArchetypeRegistry Registry, ComponentRegistry Components) Create() {
    var components = CreateRuntime().Components;
    var registry = new ArchetypeRegistry(components);
    return (new CreationPlanner(registry), registry, components);
  }

  private static CreationSet Extend(CreationPlanner planner, params ComponentTypeId[] components) {
    var set = planner.Empty;
    foreach (var component in components) {
      var extended = planner.Extend(set, component);
      Assert.NotNull(extended);
      set = extended;
    }

    return set;
  }
}

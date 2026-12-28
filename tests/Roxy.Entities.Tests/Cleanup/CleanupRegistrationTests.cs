// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.CompilerServices;
using Roxy.Entities.Registration;
using Roxy.Entities.Serialization;
using Roxy.Entities.Tests.Fixtures;
using static Roxy.Entities.Tests.Fixtures.CleanupComponents;

namespace Roxy.Entities.Tests.Cleanup;

public sealed class CleanupRegistrationTests {
  private const string TAG_NAME = "Roxy.Entities.AwaitingCleanup";

  [Fact]
  public void The_interface_is_all_that_makes_a_cleanup_component() {
    var components = CreateCleanupRuntime().Components;

    Assert.True(components.Resolve<Body>().IsCleanup);
    Assert.True(components.Resolve<Tracked>().IsCleanup);
    Assert.True(components.Resolve<Voice>().IsCleanup);
    Assert.False(components.Resolve<Position>().IsCleanup);
    Assert.False(components.Resolve<Player>().IsCleanup);
    Assert.False(components.Resolve<TestBuffers.Item>().IsCleanup);
    Assert.False(components.Resolve<AwaitingCleanup>().IsCleanup);
  }

  [Fact]
  public void Every_runtime_has_the_tag_after_the_components_of_the_application() {
    var builder = new RuntimeBuilder().RegisterComponent<Position>(nameof(Position))
      .RegisterTag<Player>(nameof(Player));
    var components = builder.Build().Components;

    Assert.True(components.Contains<AwaitingCleanup>());
    Assert.Equal(components.AwaitingCleanup, components.Resolve<AwaitingCleanup>());
    Assert.True(components.AwaitingCleanup.IsTag);
    Assert.Equal(TAG_NAME, components.AwaitingCleanup.DisplayName);
    Assert.Equal(new ComponentTypeId(3), components.AwaitingCleanup.Id);
    Assert.Equal(components.AwaitingCleanup, components.Resolve(new ComponentTypeId(3)));
    Assert.Equal(2, components.Count);
    Assert.True(new RuntimeBuilder().Build().Components.Contains<AwaitingCleanup>());
    Assert.Equal(0, new RuntimeBuilder().Build().Components.Count);
  }

  [Fact]
  public void A_cleanup_component_cannot_be_disabled() {
    var builder = new RuntimeBuilder();

    Assert.Throws<InvalidOperationException>(() => builder.RegisterComponent<Switchable>(nameof(Switchable)));
    Assert.Throws<InvalidOperationException>(() => builder.RegisterComponent<Switchable>(nameof(Switchable), 7));
    Assert.Throws<InvalidOperationException>(() => builder.RegisterTag<SwitchableTag>(nameof(SwitchableTag)));
    Assert.Equal(0, builder.Build().Components.Count);
  }

  [Fact]
  public void The_tag_belongs_to_the_runtime() {
    var builder = new RuntimeBuilder();

    Assert.Throws<InvalidOperationException>(() => builder.RegisterTag<AwaitingCleanup>("Other"));
    Assert.Throws<InvalidOperationException>(() => builder.RegisterTag<AwaitingCleanup>(TAG_NAME));
    Assert.Throws<InvalidOperationException>(() => builder.RegisterComponent<AwaitingCleanup>(TAG_NAME));
    Assert.Throws<InvalidOperationException>(() => builder.RegisterComponent<Position>(TAG_NAME));
    Assert.Throws<InvalidOperationException>(() => builder.RegisterTag<Player>(TAG_NAME));
    Assert.Throws<InvalidOperationException>(() => builder.RegisterBuffer<Voice>(TAG_NAME));
    Assert.Equal(0, builder.Build().Components.Count);
  }

  [Fact]
  public void The_tag_has_no_former_names_and_is_no_former_name() {
    var builder = new RuntimeBuilder().RegisterTag<Player>(nameof(Player)).RegisterComponent<Health>(nameof(Health));

    Assert.Throws<InvalidOperationException>(() => builder.RenameComponent<AwaitingCleanup>("Dead"));
    Assert.Throws<InvalidOperationException>(() => builder.RenameComponent<Player>(TAG_NAME));
    Assert.Throws<InvalidOperationException>(() => builder.MigrateComponent<OldHealth, Health>(TAG_NAME, 0));
    Assert.Throws<InvalidOperationException>(() => builder.DropComponent(TAG_NAME));
    // A resource has names of its own.
    builder.RegisterResource<int>(TAG_NAME).Build();
  }

  [Fact]
  public void What_every_structural_change_copies_did_not_grow()
    => Assert.Equal(48, Unsafe.SizeOf<RegisteredComponent>());

  [Component]
  private struct Switchable : ICleanupComponent, IEnableableComponent;

  [Tag]
  private struct SwitchableTag : ICleanupComponent, IEnableableComponent;

  private struct OldHealth : IMigratesTo<Health> {
    public readonly Health Migrate()
      => default;
  }
}

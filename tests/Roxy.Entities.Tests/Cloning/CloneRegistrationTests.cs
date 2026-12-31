// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.CompilerServices;
using Roxy.Entities.Registration;
using Roxy.Entities.Serialization;
using static Roxy.Entities.Tests.Fixtures.CloneComponents;
using static Roxy.Entities.Tests.Fixtures.ReferenceComponents;

namespace Roxy.Entities.Tests.Cloning;

public sealed class CloneRegistrationTests {
  [Fact]
  public void Registering_a_type_tells_whether_it_is_a_link() {
    var components = CreateCloneRuntime().Components;
    Assert.True(components.Resolve<Tank>().IsLink);
    Assert.True(components.Resolve<Wheel>().IsLink);
    Assert.True(components.Resolve<Rider>().IsLink);
    Assert.True(components.Resolve<Socket>().IsLink);
    Assert.False(components.Resolve<Pair>().IsLink);
    Assert.False(components.Resolve<Seat>().IsLink);
    Assert.False(components.Resolve<Player>().IsLink);
  }

  [Fact]
  public void A_link_without_a_mapper_is_refused_when_the_runtime_is_built() {
    const string MESSAGE =
      "'{0}' implements ILinkComponent, but it has no entity reference mapper. Add one with RuntimeBuilder.MapEntityReferences.";
    AssertRefused(MESSAGE, nameof(Tank), new RuntimeBuilder().RegisterComponent<Tank>(nameof(Tank)));
    AssertRefused(MESSAGE, nameof(Wheel), new RuntimeBuilder().RegisterBuffer<Wheel>(nameof(Wheel)));
    AssertRefused(MESSAGE, nameof(Linked), new RuntimeBuilder().RegisterTag<Linked>(nameof(Linked)));
  }

  [Fact]
  public void A_mapper_may_come_after_the_link_even_after_a_failed_build() {
    var builder = new RuntimeBuilder().RegisterComponent<Tank>(nameof(Tank));
    Assert.Throws<InvalidOperationException>(builder.Build);
    builder.MapEntityReferences(static (ref Tank tank, EntityReferenceMap map) => tank.Turret = map.Map(tank.Turret));
    Assert.True(builder.Build().Components.Contains<Tank>());
  }

  [Fact]
  public void A_registered_component_is_no_larger_than_before_it_knew_about_links()
    => Assert.Equal(48, Unsafe.SizeOf<RegisteredComponent>());

  private static void AssertRefused(string message, string name, RuntimeBuilder builder)
    => Assert.Equal(string.Format(null, message, name),
      Assert.Throws<InvalidOperationException>(builder.Build).Message);
}

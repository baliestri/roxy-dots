// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.Tests.Serialization;

public sealed class ResourceRegistrationTests {
  [Fact]
  public void RegisterResource_is_idempotent_and_rejects_conflicting_or_invalid_names() {
    var builder = new RuntimeBuilder()
      .RegisterResource<GameConfig>("GameConfig")
      .RegisterResource<GameConfig>("GameConfig");

    Assert.Throws<ArgumentNullException>(() => { builder.RegisterResource<OtherConfig>(null!); });
    Assert.Throws<ArgumentException>(() => { builder.RegisterResource<OtherConfig>(" "); });
    Assert.Throws<InvalidOperationException>(() => { builder.RegisterResource<GameConfig>("OtherName"); });
    Assert.Throws<InvalidOperationException>(() => { builder.RegisterResource<OtherConfig>("GameConfig"); });

    var runtime = builder.Build();
    Assert.Throws<InvalidOperationException>(() => { builder.RegisterResource<OtherConfig>("OtherConfig"); });

    using var world = runtime.CreateWorld();
    world.SetResource(new GameConfig { Seed = 42 });

    using var read = world.Read();
    Assert.Equal(42, read.Resource<GameConfig>().Seed);
  }

  private struct GameConfig {
    public int Seed;
  }

  private struct OtherConfig {
    public int Value = 0;

    public OtherConfig() { }
  }
}

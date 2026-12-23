// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Stride.Tests.Fixtures;

namespace Roxy.Entities.Stride.Tests;

/// <summary>What needs no engine; the engine smoke covers the rest.</summary>
public sealed class CrowdRendererTests {
  [Fact]
  public void Null_arguments_are_refused() {
    using var world = new RuntimeBuilder().AddModule<StrideModule>().AddModule<TestModule>().Build().CreateWorld();

    Assert.Throws<ArgumentNullException>("world", () => new CrowdRenderer<Crowd>(null!, null!, null!));
    Assert.Throws<ArgumentNullException>("game", () => new CrowdRenderer<Crowd>(world, null!, null!));
  }
}

// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Godot.Tests.Fixtures;

namespace Roxy.Entities.Godot.Tests;

/// <summary>What needs no engine; the headless smoke covers the rest.</summary>
public sealed class CrowdRendererTests {
  [Fact]
  public void Null_arguments_are_refused() {
    using var world = new RuntimeBuilder().AddModule<GodotModule>().AddModule<TestModule>().Build().CreateWorld();

    Assert.Throws<ArgumentNullException>("world", () => new CrowdRenderer<Crowd>(null!, null!));
    Assert.Throws<ArgumentNullException>("multiMesh", () => new CrowdRenderer<Crowd>(world, null!));
  }
}

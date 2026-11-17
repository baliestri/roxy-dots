// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.Tests.Fixtures;

/// <summary>Components that can be disabled, registered next to the common ones in a runtime of their own.</summary>
internal static class EnableableComponents {
  internal static Runtime CreateEnableableRuntime()
    => new RuntimeBuilder()
      .RegisterComponent<Position>(nameof(Position))
      .RegisterComponent<Velocity>(nameof(Velocity))
      .RegisterComponent<Health>(nameof(Health))
      .RegisterTag<Player>(nameof(Player))
      .RegisterComponent<Stunned>(nameof(Stunned))
      .RegisterTag<Visible>(nameof(Visible))
      .Build();

  [Component]
  internal struct Stunned(float seconds) : IEnableableComponent {
    public float Seconds = seconds;
  }

  [Tag]
  internal readonly struct Visible : IEnableableComponent;
}

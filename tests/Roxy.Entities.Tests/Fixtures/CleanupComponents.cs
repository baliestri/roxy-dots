// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;

namespace Roxy.Entities.Tests.Fixtures;

/// <summary>Components, tags, and buffers that survive the destruction of their entity.</summary>
[SuppressMessage("ReSharper", "NotAccessedPositionalProperty.Global",
  Justification = "Tests compare values through record equality.")]
internal static class CleanupComponents {
  /// <summary>The inline capacity of <see cref="Voice" /> in <see cref="CreateCleanupRuntime" />.</summary>
  internal const int INLINE_VOICES = 2;

  internal static Runtime CreateCleanupRuntime()
    => new RuntimeBuilder()
      .RegisterComponent<Position>(nameof(Position))
      .RegisterComponent<Body>(nameof(Body))
      .RegisterComponent<Health>(nameof(Health))
      .RegisterComponent<Sound>(nameof(Sound))
      .RegisterTag<Player>(nameof(Player))
      .RegisterTag<Tracked>(nameof(Tracked))
      .RegisterComponent<EnableableComponents.Stunned>(nameof(EnableableComponents.Stunned))
      .RegisterBuffer<TestBuffers.Item>(nameof(TestBuffers.Item), inlineCapacity: TestBuffers.INLINE_ITEMS)
      .RegisterBuffer<Voice>(nameof(Voice), inlineCapacity: INLINE_VOICES)
      .Build();

  internal static Voice[] Voices(int count)
    => [.. Enumerable.Range(0, count).Select(static value => new Voice(value))];

  [Component]
  internal record struct Body(int Handle) : ICleanupComponent;

  [Component]
  internal record struct Sound(long Handle) : ICleanupComponent;

  [Tag]
  internal readonly struct Tracked : ICleanupComponent;

  [BufferElement(InlineCapacity = INLINE_VOICES)]
  internal readonly record struct Voice(int Handle) : IBufferElement, ICleanupComponent;
}

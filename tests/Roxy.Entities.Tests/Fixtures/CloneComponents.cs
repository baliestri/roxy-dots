// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using Roxy.Entities.Serialization;
using static Roxy.Entities.Tests.Fixtures.CleanupComponents;
using static Roxy.Entities.Tests.Fixtures.EnableableComponents;
using static Roxy.Entities.Tests.Fixtures.ReferenceComponents;

namespace Roxy.Entities.Tests.Fixtures;

/// <summary>Every kind of component, with links that are values, buffers, cleanup buffers, and ones that can be disabled.</summary>
internal static class CloneComponents {
  /// <summary>How many <see cref="Wheel" /> a row holds.</summary>
  internal const int INLINE_WHEELS = 2;

  internal static RuntimeBuilder CreateCloneBuilder()
    => CreateReferenceBuilder()
      .RegisterComponent<Body>(nameof(Body))
      .RegisterTag<Tracked>(nameof(Tracked))
      .RegisterBuffer<Voice>(nameof(Voice), inlineCapacity: INLINE_VOICES)
      .RegisterComponent<Stunned>(nameof(Stunned))
      .RegisterTag<Visible>(nameof(Visible))
      .RegisterComponent<Tank>(nameof(Tank))
      .MapEntityReferences(static (ref Tank tank, EntityReferenceMap map) => tank.Turret = map.Map(tank.Turret))
      .RegisterBuffer<Wheel>(nameof(Wheel), inlineCapacity: INLINE_WHEELS)
      .MapEntityReferences(static (ref Wheel wheel, EntityReferenceMap map)
        => wheel = new Wheel(map.Map(wheel.Value)))
      .RegisterBuffer<Rider>(nameof(Rider), inlineCapacity: 1)
      .MapEntityReferences(static (ref Rider rider, EntityReferenceMap map)
        => rider = new Rider(map.Map(rider.Value)))
      .RegisterComponent<Socket>(nameof(Socket))
      .MapEntityReferences(static (ref Socket socket, EntityReferenceMap map)
        => socket = new Socket(map.Map(socket.Held)));

  internal static Runtime CreateCloneRuntime()
    => CreateCloneBuilder().Build();

  [Component]
  [StructLayout(LayoutKind.Sequential)]
  internal record struct Tank(Entity Turret, int Number) : ILinkComponent;

  [BufferElement(InlineCapacity = INLINE_WHEELS)]
  internal readonly record struct Wheel(Entity Value) : IBufferElement, ILinkComponent;

  /// <summary>A link that leads to the group and is not copied, like the children of a hierarchy.</summary>
  [BufferElement(InlineCapacity = 1)]
  internal readonly record struct Rider(Entity Value) : IBufferElement, ICleanupComponent, ILinkComponent;

  [Component]
  internal readonly record struct Socket(Entity Held) : IEnableableComponent, ILinkComponent;

  /// <summary>A link that is a tag, so it can name nothing.</summary>
  [Tag]
  [SuppressMessage("ReSharper", "UnusedType.Global", Justification = "Only its registration is tested.")]
  internal readonly struct Linked : ILinkComponent;
}

// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;

namespace Roxy.Entities.Tests.Fixtures;

[SuppressMessage("ReSharper", "NotAccessedPositionalProperty.Global",
  Justification = "Tests compare elements through record equality.")]
internal static class TestBuffers {
  /// <summary>The inline capacity of <see cref="Item" /> in <see cref="CreateBufferRuntime" />.</summary>
  internal const int INLINE_ITEMS = 4;

  internal static Runtime CreateBufferRuntime()
    => CreateBuilder().Build();

  internal static RuntimeBuilder CreateBuilder()
    => new RuntimeBuilder()
      .RegisterComponent<Health>(nameof(Health))
      .RegisterComponent<Position>(nameof(Position))
      .RegisterTag<Player>(nameof(Player))
      .RegisterBuffer<Item>(nameof(Item), inlineCapacity: INLINE_ITEMS)
      .RegisterBuffer<Outside>(nameof(Outside), inlineCapacity: 0)
      .RegisterBuffer<Link>(nameof(Link));

  internal static Item[] Items(int count, int first = 0)
    => [.. Enumerable.Range(first, count).Select(static value => new Item(value))];

  [BufferElement(InlineCapacity = INLINE_ITEMS)]
  internal readonly record struct Item(int Value) : IBufferElement;

  /// <summary>A buffer with no room in the chunk.</summary>
  [BufferElement(InlineCapacity = 0)]
  internal readonly record struct Outside(long Value) : IBufferElement;

  /// <summary>A buffer with the default capacity.</summary>
  [BufferElement]
  internal readonly record struct Link(Entity Target) : IBufferElement;

  [BufferElement]
  internal readonly record struct Small(byte Value) : IBufferElement;

  [BufferElement]
  [StructLayout(LayoutKind.Sequential)]
  internal readonly record struct Triple(int A, int B, int C) : IBufferElement;

  [BufferElement]
  [StructLayout(LayoutKind.Sequential, Size = 200)]
  internal record struct Large(int Value) : IBufferElement;

  [BufferElement]
  [StructLayout(LayoutKind.Sequential, Size = 16385)]
  internal struct Enormous : IBufferElement;

  [BufferElement]
  internal struct Switchable : IBufferElement, IEnableableComponent;

  [BufferElement]
  internal struct Unregistered : IBufferElement;
}

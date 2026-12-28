// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.CompilerServices;
using Roxy.Entities.Registration;
using Roxy.Entities.Storage;
using static Roxy.Entities.Tests.Fixtures.TestBuffers;

namespace Roxy.Entities.Tests.Buffers;

public sealed class BufferRegistrationTests {
  [Fact]
  public void The_default_capacity_is_what_fits_in_128_bytes() {
    Assert.Equal(128, Register<Small>(null).InlineCapacity);
    Assert.Equal(32, Register<Item>(null).InlineCapacity);
    Assert.Equal(10, Register<Triple>(null).InlineCapacity);
    Assert.Equal(8, Register<Link>(null).InlineCapacity);
    Assert.Equal(0, Register<Large>(null).InlineCapacity);
  }

  [Theory]
  [InlineData(0, 16)]
  [InlineData(1, 32)]
  [InlineData(4, 32)]
  [InlineData(5, 48)]
  public void A_row_is_the_header_and_the_inline_elements_rounded_up(int inlineCapacity, int rowSize) {
    var component = Register<Item>(inlineCapacity);

    Assert.True(component.IsBuffer);
    Assert.False(component.IsTag);
    Assert.False(component.IsValue);
    Assert.Equal(4, component.ElementSize);
    Assert.Equal(inlineCapacity, component.InlineCapacity);
    Assert.Equal(rowSize, component.StorageSize);
  }

  [Fact]
  public void The_header_has_the_same_size_on_every_platform()
    => Assert.Equal(BufferHeader.BYTES, Unsafe.SizeOf<BufferHeader>());

  [Fact]
  public void The_largest_capacity_that_fits_is_accepted_and_the_next_is_not() {
    // One entity takes the first 64 bytes of the payload, and the header of the buffer 16 more.
    const int LARGEST = (16384 - 64 - 16) / 4;
    using var world = new RuntimeBuilder().RegisterBuffer<Item>(nameof(Item), inlineCapacity: LARGEST).Build()
      .CreateWorld();
    var entity = world.Create();
    world.AddBuffer(entity, Items(LARGEST));

    using (var read = world.Read()) {
      Assert.Equal(Items(LARGEST), read.GetBuffer<Item>(entity).AsReadOnlySpan());
    }

    Assert.Equal(0, world.GetStatistics().BufferBlockCount);
    Assert.Throws<InvalidOperationException>(()
      => new RuntimeBuilder().RegisterBuffer<Item>(nameof(Item), inlineCapacity: LARGEST + 1));
    Assert.Throws<InvalidOperationException>(()
      => new RuntimeBuilder().RegisterBuffer<Item>(nameof(Item), inlineCapacity: int.MaxValue));
  }

  [Fact]
  public void Invalid_buffers_are_refused() {
    var builder = new RuntimeBuilder();

    Assert.Equal("inlineCapacity", Assert.Throws<ArgumentOutOfRangeException>(()
      => builder.RegisterBuffer<Item>(nameof(Item), inlineCapacity: -1)).ParamName);
    Assert.Throws<InvalidOperationException>(()
      => builder.RegisterBuffer<Enormous>(nameof(Enormous), inlineCapacity: 0));
    Assert.Throws<InvalidOperationException>(() => builder.RegisterBuffer<Switchable>(nameof(Switchable)));
    Assert.Throws<ArgumentException>(() => builder.RegisterBuffer<Item>(" "));
    Assert.Throws<InvalidOperationException>(() => builder.RegisterComponent<Item>(nameof(Item)));
    Assert.Throws<InvalidOperationException>(() => builder.RegisterComponent<Item>(nameof(Item), 7));
    Assert.Throws<InvalidOperationException>(() => builder.RegisterTag<Item>(nameof(Item)));
    Assert.Equal(0, builder.Build().Components.Count);
    Assert.Throws<InvalidOperationException>(() => builder.RegisterBuffer<Item>(nameof(Item)));
  }

  [Fact]
  public void An_equivalent_registration_is_accepted_and_merges_the_hash() {
    var components = new RuntimeBuilder()
      .RegisterBuffer<Item>(nameof(Item))
      .RegisterBuffer<Item>(nameof(Item), 7, 32)
      .RegisterBuffer<Item>(nameof(Item))
      .Build().Components;

    Assert.Equal(1, components.Count);
    Assert.Equal(7UL, components.Resolve<Item>().LayoutHash);
  }

  [Fact]
  public void A_conflicting_registration_is_refused() {
    var builder = new RuntimeBuilder().RegisterBuffer<Item>(nameof(Item), 7, 4);

    Assert.Throws<InvalidOperationException>(() => builder.RegisterBuffer<Item>(nameof(Item), 7, 5));
    Assert.Throws<InvalidOperationException>(() => builder.RegisterBuffer<Item>(nameof(Item), 8, 4));
    Assert.Throws<InvalidOperationException>(() => builder.RegisterBuffer<Item>("Other", 7, 4));
  }

  [Fact]
  public void The_layout_lists_only_the_columns_that_are_buffers() {
    var components = CreateBufferRuntime().Components;
    var health = components.Resolve<Health>();
    var item = components.Resolve<Item>();
    var link = components.Resolve<Link>();

    var layout = ChunkLayout.Create([health, item, link]);

    Assert.Equal(3, layout.Columns.Length);
    Assert.Equal(2, layout.BufferColumns.Length);
    var column = layout.BufferColumns[0];
    Assert.Equal(new BufferColumnLayout(item.Id, layout.GetColumn(item.Id).Offset, 32, 4, INLINE_ITEMS), column);
    Assert.Equal(0, column.Offset % ChunkLayout.ALIGNMENT);
    Assert.Equal(link.Id, layout.BufferColumns[1].Id);
    Assert.Equal(0, ChunkLayout.Create([health]).BufferColumns.Length);
  }

  private static RegisteredComponent Register<T>(int? inlineCapacity) where T : unmanaged, IBufferElement
    => new RuntimeBuilder().RegisterBuffer<T>(typeof(T).Name, inlineCapacity: inlineCapacity).Build().Components
      .Resolve<T>();
}

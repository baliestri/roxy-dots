// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Roxy.Entities.Registration;
using Roxy.Entities.Storage;

namespace Roxy.Entities.Tests.Storage;

public sealed class ChunkLayoutTests {
  [Fact]
  public void Position_velocity_layout_matches_the_approved_example() {
    var runtime = CreateRuntime();
    var position = runtime.Components.Resolve<Position>();
    var velocity = runtime.Components.Resolve<Velocity>();
    var layout = ChunkLayout.Create([position, velocity]);

    Assert.Equal(12, Unsafe.SizeOf<Position>());
    Assert.Equal(12, Unsafe.SizeOf<Velocity>());
    Assert.Equal(408, layout.Capacity);
    Assert.Equal(0, layout.EntityOffset);
    Assert.Equal(6528, layout.GetColumn(position.Id).Offset);
    Assert.Equal(11456, layout.GetColumn(velocity.Id).Offset);
    Assert.Equal(Unsafe.SizeOf<Position>(), layout.GetColumn(position.Id).ElementSize);
    Assert.Equal(Unsafe.SizeOf<Velocity>(), layout.GetColumn(velocity.Id).ElementSize);
    AssertLayout([position, velocity], layout);
  }

  [Fact]
  public void Empty_composition_uses_the_entire_payload_for_entities() {
    var layout = ChunkLayout.Create([]);

    Assert.Equal(16384, ChunkLayout.PAYLOAD_BYTES);
    Assert.Equal(64, ChunkLayout.ALIGNMENT);
    Assert.Equal(16, Unsafe.SizeOf<Entity>());
    Assert.Equal(1024, layout.Capacity);
    Assert.Equal(0, layout.EntityOffset);
    Assert.True(layout.Columns.IsEmpty);
    AssertLayout([], layout);
    Assert.Throws<InvalidOperationException>(() => layout.GetColumn(new ComponentTypeId(1)));
  }

  [Fact]
  public void Tags_have_no_columns_and_do_not_reduce_capacity() {
    var registry = new RuntimeBuilder()
      .RegisterTag<Player>(nameof(Player))
      .RegisterTag<OtherTag>(nameof(OtherTag))
      .Build().Components;
    RegisteredComponent[] components = [registry.Resolve<Player>(), registry.Resolve<OtherTag>()];
    var layout = ChunkLayout.Create(components);

    Assert.Equal(1024, layout.Capacity);
    Assert.True(layout.Columns.IsEmpty);
    AssertLayout(components, layout);
    foreach (var component in components)
      Assert.Throws<InvalidOperationException>(() => layout.GetColumn(component.Id));
  }

  [Fact]
  public void Interleaved_tags_are_skipped_and_columns_follow_registry_local_ids() {
    var registry = new RuntimeBuilder()
      .RegisterTag<Player>(nameof(Player))
      .RegisterComponent<Velocity>(nameof(Velocity))
      .RegisterTag<OtherTag>(nameof(OtherTag))
      .RegisterComponent<Position>(nameof(Position))
      .RegisterTag<LastTag>(nameof(LastTag))
      .Build().Components;
    RegisteredComponent[] components = [
      registry.Resolve<Player>(), registry.Resolve<Velocity>(), registry.Resolve<OtherTag>(),
      registry.Resolve<Position>(), registry.Resolve<LastTag>()
    ];
    var layout = ChunkLayout.Create(components);

    Assert.Equal(408, layout.Capacity);
    Assert.Equal(2, layout.Columns.Length);
    Assert.Equal(registry.Resolve<Velocity>().Id, layout.Columns[0].Id);
    Assert.Equal(registry.Resolve<Position>().Id, layout.Columns[1].Id);
    Assert.Equal(6528, layout.GetColumn(registry.Resolve<Velocity>().Id).Offset);
    Assert.Equal(11456, layout.GetColumn(registry.Resolve<Position>().Id).Offset);
    AssertLayout(components, layout);
    Assert.Throws<InvalidOperationException>(() => layout.GetColumn(registry.Resolve<Player>().Id));
    Assert.Throws<InvalidOperationException>(() => layout.GetColumn(registry.Resolve<OtherTag>().Id));
    Assert.Throws<InvalidOperationException>(() => layout.GetColumn(registry.Resolve<LastTag>().Id));
    Assert.Throws<InvalidOperationException>(() => layout.GetColumn(default));
    Assert.Throws<InvalidOperationException>(() => layout.GetColumn(new ComponentTypeId(6)));
  }

  [Fact]
  public void Largest_single_row_fits_exactly_but_one_more_byte_is_rejected() {
    var registry = new RuntimeBuilder()
      .RegisterComponent<SingleRow>(nameof(SingleRow))
      .RegisterComponent<TooLargeRow>(nameof(TooLargeRow))
      .Build().Components;
    var component = registry.Resolve<SingleRow>();
    var layout = ChunkLayout.Create([component]);

    Assert.Equal(16320, Unsafe.SizeOf<SingleRow>());
    Assert.Equal(16321, Unsafe.SizeOf<TooLargeRow>());
    Assert.Equal(1, layout.Capacity);
    Assert.Equal(64, layout.GetColumn(component.Id).Offset);
    Assert.Equal(16384, layout.GetColumn(component.Id).Offset + layout.GetColumn(component.Id).ElementSize);
    AssertLayout([component], layout);
    Assert.Throws<InvalidOperationException>(() => ChunkLayout.Create([registry.Resolve<TooLargeRow>()]));
  }

  [Fact]
  public void Payload_sized_component_is_rejected_without_a_larger_payload_fallback() {
    var component = CreateRuntime().Components.Resolve<Oversized>();

    Assert.Equal(16384, Unsafe.SizeOf<Oversized>());
    Assert.Throws<InvalidOperationException>(() => ChunkLayout.Create([component]));
  }

  [Fact]
  public void Layout_owns_its_columns_independently_of_the_input_array() {
    var registry = CreateRuntime().Components;
    var position = registry.Resolve<Position>();
    RegisteredComponent[] components = [position, registry.Resolve<Velocity>()];
    var layout = ChunkLayout.Create(components);
    var snapshot = layout.Columns.ToArray();

    components[0] = registry.Resolve<Oversized>();
    components[1] = registry.Resolve<Player>();
    var copy = layout.GetColumn(position.Id) with { Offset = 0 };

    Assert.Equal(0, copy.Offset);
    Assert.Equal(408, layout.Capacity);
    Assert.Equal(snapshot, layout.Columns.ToArray());
    Assert.Equal(6528, layout.GetColumn(position.Id).Offset);
  }

  [Fact]
  public void Every_candidate_capacity_matches_an_independent_oracle_across_compositions() {
    var registry = new RuntimeBuilder()
      .RegisterTag<Player>(nameof(Player))
      .RegisterComponent<Position>(nameof(Position))
      .RegisterComponent<Velocity>(nameof(Velocity))
      .RegisterComponent<Health>(nameof(Health))
      .RegisterComponent<OneByte>(nameof(OneByte))
      .RegisterComponent<ThreeBytes>(nameof(ThreeBytes))
      .RegisterComponent<CacheLine>(nameof(CacheLine))
      .RegisterComponent<SingleRow>(nameof(SingleRow))
      .Build().Components;
    RegisteredComponent[] available = [
      registry.Resolve<Player>(), registry.Resolve<Position>(), registry.Resolve<Velocity>(),
      registry.Resolve<Health>(),
      registry.Resolve<OneByte>(), registry.Resolve<ThreeBytes>(), registry.Resolve<CacheLine>(),
      registry.Resolve<SingleRow>()
    ];
    Assert.Equal(Unsafe.SizeOf<OneByte>(), available[4].StorageSize);
    Assert.Equal(Unsafe.SizeOf<ThreeBytes>(), available[5].StorageSize);
    Assert.Equal(Unsafe.SizeOf<CacheLine>(), available[6].StorageSize);
    Assert.Equal(1, available[4].StorageSize);
    Assert.Equal(3, available[5].StorageSize);
    Assert.Equal(64, available[6].StorageSize);

    for (var mask = 0; mask < 1 << available.Length; mask++) {
      var components = new List<RegisteredComponent>();
      for (var index = 0; index < available.Length; index++)
        if ((mask & 1 << index) != 0) {
          components.Add(available[index]);
        }

      var input = components.ToArray();
      var expectedCapacity = 0;
      for (var count = 1; count <= 1024; count++)
        if (OracleEnd(input, count) <= 16384) {
          expectedCapacity = count;
        }

      if (expectedCapacity == 0) {
        Assert.Throws<InvalidOperationException>(() => ChunkLayout.Create(input));
        continue;
      }

      var layout = ChunkLayout.Create(input);
      Assert.Equal(expectedCapacity, layout.Capacity);
      AssertLayout(input, layout);
      for (var count = 1; count <= 1024; count++)
        Assert.Equal(count <= layout.Capacity, OracleEnd(input, count) <= 16384);
    }
  }

  [Theory]
  [InlineData(0, 4, false)]
  [InlineData(-1, 4, false)]
  [InlineData(1, 0, false)]
  [InlineData(1, -1, false)]
  [InlineData(1, 4, true)]
  public void Invalid_internal_metadata_is_rejected(int id, int size, bool tag) {
    var component = new RegisteredComponent(typeof(int), new ComponentTypeId(id), size, tag, "Invalid");

    Assert.Throws<ArgumentException>(() => ChunkLayout.Create([component]));
  }

  [Theory]
  [InlineData(1)]
  [InlineData(2)]
  public void Duplicate_or_descending_ids_are_rejected(int firstId) {
    var first = new RegisteredComponent(typeof(int), new ComponentTypeId(firstId), 4, false, "First");
    var second = new RegisteredComponent(typeof(int), new ComponentTypeId(1), 0, true, "Tag");

    Assert.Throws<ArgumentException>(() => ChunkLayout.Create([first, second]));
  }

  private static void AssertLayout(ReadOnlySpan<RegisteredComponent> components, ChunkLayout layout) {
    Assert.InRange(layout.Capacity, 1, 1024);
    Assert.Equal(0, layout.EntityOffset);
    var end = (long)layout.Capacity * Unsafe.SizeOf<Entity>();
    var columnIndex = 0;
    foreach (var component in components) {
      if (component.IsTag) {
        continue;
      }

      var column = layout.Columns[columnIndex++];
      Assert.Equal(component.Id, column.Id);
      Assert.Equal(column, layout.GetColumn(component.Id));
      Assert.Equal(component.StorageSize, column.ElementSize);
      Assert.Equal(0, column.Offset % 64);
      Assert.Equal((end + 63) / 64 * 64, column.Offset);
      Assert.True(column.Offset >= end);
      end = column.Offset + (long)layout.Capacity * column.ElementSize;
      Assert.InRange(end, 0, 16384);
    }

    Assert.Equal(columnIndex, layout.Columns.Length);
    Assert.Equal(OracleEnd(components, layout.Capacity), end);
    if (layout.Capacity < 1024) {
      Assert.True(OracleEnd(components, layout.Capacity + 1) > 16384);
    }
  }

  private static long OracleEnd(ReadOnlySpan<RegisteredComponent> components, int count) {
    var cursor = (long)count * Unsafe.SizeOf<Entity>();
    foreach (var component in components)
      if (!component.IsTag) {
        cursor = (cursor + 63) / 64 * 64 + (long)count * component.StorageSize;
      }

    return cursor;
  }

  private readonly struct OtherTag : IComponent;

  private readonly struct LastTag : IComponent;

  [StructLayout(LayoutKind.Sequential, Size = 1)]
  private readonly struct OneByte : IComponent;

  [StructLayout(LayoutKind.Sequential, Size = 3)]
  private readonly struct ThreeBytes : IComponent;

  [StructLayout(LayoutKind.Sequential, Size = 64)]
  private readonly struct CacheLine : IComponent;

  [StructLayout(LayoutKind.Sequential, Size = 16320)]
  private readonly struct SingleRow : IComponent;

  [StructLayout(LayoutKind.Sequential, Size = 16321)]
  private readonly struct TooLargeRow : IComponent;
}

// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Roxy.Entities.Storage;

namespace Roxy.Entities.Tests.Storage;

public sealed class EntityTableTests {
  [Fact]
  public void Reused_slot_invalidates_the_previous_generation() {
    var table = new EntityTable();
    var first = table.Reserve();
    table.Publish(first, new EntityLocation(1, 0));
    table.Destroy(first.Index, first.Generation);
    var second = table.Reserve();
    table.Publish(second, new EntityLocation(2, 3));

    Assert.Equal(first.Index, second.Index);
    Assert.Equal(first.Generation + 1, second.Generation);
    Assert.False(table.TryLocate(first.Index, first.Generation, out var missing));
    Assert.Equal(default, missing);
    Assert.True(table.TryLocate(second.Index, second.Generation, out var location));
    Assert.Equal(new EntityLocation(2, 3), location);
    var current = table.ReadSlot(second.Index);
    Assert.Throws<InvalidOperationException>(() => table.Move(first.Index, first.Generation, new EntityLocation(4, 5)));
    Assert.Throws<InvalidOperationException>(() => table.Destroy(first.Index, first.Generation));
    Assert.Throws<InvalidOperationException>(() => table.Publish(first, new EntityLocation(4, 5)));
    Assert.Throws<InvalidOperationException>(() => table.Cancel(first));
    Assert.Equal(current, table.ReadSlot(second.Index));
    Assert.Equal(1u, table.AliveCount);
    Assert.Equal(1u, table.AllocatedSlotCount);
    Assert.Equal(1, table.PageCount);
  }

  [Fact]
  public void Slot_has_four_uint_fields_in_the_approved_16_byte_order() {
    var slot = new EntitySlot { Generation = 1, ChunkId = 2, Row = 3, NextFree = 4 };

    Assert.Equal(16, Unsafe.SizeOf<EntitySlot>());
    Assert.False(RuntimeHelpers.IsReferenceOrContainsReferences<EntitySlot>());
    Assert.Equal(new uint[] { 1, 2, 3, 4 },
      MemoryMarshal.Cast<EntitySlot, uint>(MemoryMarshal.CreateReadOnlySpan(ref slot, 1)).ToArray());
  }

  [Fact]
  public void Empty_table_allocates_no_pages_and_zero_generation_is_rejected() {
    var table = new EntityTable();

    Assert.Equal(0u, table.AliveCount);
    Assert.Equal(0u, table.AllocatedSlotCount);
    Assert.Equal(0, table.PageCount);
    Assert.False(table.TryLocate(0, 1, out var location));
    Assert.Equal(default, location);
    Assert.Throws<ArgumentOutOfRangeException>(() => new EntityTable(0));
    Assert.Throws<ArgumentOutOfRangeException>(() => table.ReadSlot(0));
  }

  [Fact]
  public void Reservation_is_not_alive_until_published() {
    var table = new EntityTable();
    var reservation = table.Reserve();

    Assert.Equal(new EntityReservation(0, 1), reservation);
    Assert.Equal(0u, table.AliveCount);
    Assert.Equal(1u, table.AllocatedSlotCount);
    Assert.Equal(1, table.PageCount);
    Assert.False(table.TryLocate(reservation.Index, reservation.Generation, out var location));
    Assert.Equal(default, location);
    var slot = table.ReadSlot(reservation.Index);
    Assert.Equal(1u, slot.Generation);
    Assert.Equal(0u, slot.ChunkId);
    Assert.Equal(0u, slot.Row);
    Assert.Throws<InvalidOperationException>(()
      => table.Move(reservation.Index, reservation.Generation, new EntityLocation(1, 0)));
    Assert.Throws<InvalidOperationException>(() => table.Destroy(reservation.Index, reservation.Generation));
    Assert.Equal(slot, table.ReadSlot(reservation.Index));

    table.Publish(reservation, new EntityLocation(1, uint.MaxValue));

    Assert.Equal(1u, table.AliveCount);
    Assert.True(table.TryLocate(reservation.Index, reservation.Generation, out location));
    Assert.Equal(new EntityLocation(1, uint.MaxValue), location);
  }

  [Fact]
  public void Growing_past_4096_slots_preserves_every_existing_slot() {
    var table = new EntityTable();
    var snapshots = new EntitySlot[4096];
    for (uint index = 0; index < 4096; index++) {
      var reservation = table.Reserve();
      Assert.Equal(index, reservation.Index);
      table.Publish(reservation, new EntityLocation(index + 1, index));
      snapshots[index] = table.ReadSlot(index);
    }

    Assert.Equal(1, table.PageCount);
    Assert.Equal(4096u, table.AliveCount);
    Assert.Equal(4096u, table.AllocatedSlotCount);
    var last = table.Reserve();
    Assert.Equal(4096u, last.Index);
    Assert.Equal(2, table.PageCount);
    Assert.Equal(4096u, table.AliveCount);
    table.Publish(last, new EntityLocation(4097, 4096));

    Assert.Equal(4097u, table.AliveCount);
    Assert.Equal(4097u, table.AllocatedSlotCount);
    for (uint index = 0; index < 4096; index++) {
      Assert.Equal(snapshots[index], table.ReadSlot(index));
      Assert.True(table.TryLocate(index, 1, out var location));
      Assert.Equal(new EntityLocation(index + 1, index), location);
    }

    Assert.True(table.TryLocate(last.Index, last.Generation, out var lastLocation));
    Assert.Equal(new EntityLocation(4097, 4096), lastLocation);
  }

  [Fact]
  public void Read_slot_returns_an_independent_copy() {
    var table = new EntityTable();
    var reservation = table.Reserve();
    table.Publish(reservation, new EntityLocation(2, 3));
    var snapshot = table.ReadSlot(reservation.Index);
    snapshot.Generation = 42;
    snapshot.ChunkId = 43;
    snapshot.Row = 44;
    snapshot.NextFree = 45;

    var current = table.ReadSlot(reservation.Index);
    Assert.Equal(1u, current.Generation);
    Assert.Equal(2u, current.ChunkId);
    Assert.Equal(3u, current.Row);
    Assert.NotEqual(snapshot, current);
  }

  [Fact]
  public void Cancellation_recycles_without_publishing_and_invalidates_old_copies() {
    var table = new EntityTable();
    var first = table.Reserve();
    table.Cancel(first);
    var canceled = table.ReadSlot(first.Index);
    Assert.Equal(first.Generation + 1, canceled.Generation);
    Assert.Equal(0u, canceled.ChunkId);
    Assert.Equal(0u, canceled.Row);
    Assert.Throws<InvalidOperationException>(() => table.Cancel(first));
    Assert.Throws<InvalidOperationException>(() => table.Publish(first, new EntityLocation(1, 0)));

    var second = table.Reserve();
    Assert.Equal(first.Index, second.Index);
    Assert.NotEqual(first.Generation, second.Generation);
    var reserved = table.ReadSlot(second.Index);
    Assert.Throws<InvalidOperationException>(() => table.Cancel(first));
    Assert.Throws<InvalidOperationException>(() => table.Publish(first, new EntityLocation(1, 0)));
    Assert.Equal(reserved, table.ReadSlot(second.Index));
    Assert.Equal(0u, table.AliveCount);
    Assert.Equal(1u, table.AllocatedSlotCount);
    Assert.Equal(1, table.PageCount);
    table.Publish(second, new EntityLocation(3, 4));
    Assert.Equal(1u, table.AliveCount);
  }

  [Fact]
  public void Free_list_reuses_multiple_slots_without_cycles_or_touching_live_slots() {
    var table = new EntityTable();
    var first = table.Reserve();
    var middle = table.Reserve();
    var last = table.Reserve();
    table.Publish(first, new EntityLocation(1, 0));
    table.Publish(middle, new EntityLocation(1, 1));
    table.Publish(last, new EntityLocation(1, 2));
    var middleSnapshot = table.ReadSlot(middle.Index);
    table.Destroy(first.Index, first.Generation);
    table.Destroy(last.Index, last.Generation);

    var reusedLast = table.Reserve();
    var reusedFirst = table.Reserve();
    var fresh = table.Reserve();

    Assert.Equal(last.Index, reusedLast.Index);
    Assert.Equal(first.Index, reusedFirst.Index);
    Assert.Equal(3u, fresh.Index);
    Assert.Equal(middleSnapshot, table.ReadSlot(middle.Index));
    table.Publish(reusedLast, new EntityLocation(2, 0));
    table.Publish(reusedFirst, new EntityLocation(2, 1));
    table.Cancel(fresh);
    Assert.Equal(3u, table.AliveCount);
    Assert.Equal(4u, table.AllocatedSlotCount);
    Assert.Equal(fresh.Index, table.Reserve().Index);
  }

  [Fact]
  public void Destroy_clears_location_and_advances_generation_before_reuse() {
    var table = new EntityTable();
    var reservation = table.Reserve();
    table.Publish(reservation, new EntityLocation(2, 3));
    table.Destroy(reservation.Index, reservation.Generation);

    var dead = table.ReadSlot(reservation.Index);
    Assert.Equal(0u, dead.ChunkId);
    Assert.Equal(0u, dead.Row);
    Assert.Equal(2u, dead.Generation);
    Assert.Equal(0u, table.AliveCount);
    Assert.False(table.TryLocate(reservation.Index, reservation.Generation, out var location));
    Assert.Equal(default, location);
    Assert.False(table.TryLocate(reservation.Index, dead.Generation, out var _));
    Assert.Throws<InvalidOperationException>(() => table.Destroy(reservation.Index, reservation.Generation));
    Assert.Throws<InvalidOperationException>(() => table.Destroy(reservation.Index, dead.Generation));
    Assert.Throws<InvalidOperationException>(()
      => table.Move(reservation.Index, dead.Generation, new EntityLocation(3, 4)));
    var deadReservation = reservation with { Generation = dead.Generation };
    Assert.Throws<InvalidOperationException>(() => table.Cancel(deadReservation));
    Assert.Throws<InvalidOperationException>(() => table.Publish(deadReservation, new EntityLocation(3, 4)));
    Assert.Equal(dead, table.ReadSlot(reservation.Index));
    Assert.Equal(deadReservation, table.Reserve());
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void Final_generation_is_retired_on_destroy_or_cancel(bool cancel) {
    var table = new EntityTable(uint.MaxValue);
    var first = table.Reserve();
    Assert.Equal(uint.MaxValue, first.Generation);
    if (cancel) {
      table.Cancel(first);
    }
    else {
      table.Publish(first, new EntityLocation(1, 1));
      table.Destroy(first.Index, first.Generation);
    }

    var retired = table.ReadSlot(first.Index);
    Assert.Equal(uint.MaxValue, retired.Generation);
    Assert.Equal(0u, retired.ChunkId);
    Assert.Equal(0u, retired.Row);
    Assert.False(table.TryLocate(first.Index, first.Generation, out var _));
    Assert.Throws<InvalidOperationException>(() => table.Publish(first, new EntityLocation(1, 0)));
    Assert.Throws<InvalidOperationException>(() => table.Cancel(first));
    var next = table.Reserve();
    Assert.Equal(1u, next.Index);
    Assert.Equal(uint.MaxValue, next.Generation);
    Assert.Equal(0u, table.AliveCount);
    Assert.Equal(2u, table.AllocatedSlotCount);
    Assert.Equal(1, table.PageCount);
  }

  [Fact]
  public void Penultimate_generation_can_be_reused_once_then_retires() {
    var table = new EntityTable(uint.MaxValue - 1);
    var first = table.Reserve();
    table.Publish(first, new EntityLocation(1, 0));
    table.Destroy(first.Index, first.Generation);
    var final = table.Reserve();
    Assert.Equal(first.Index, final.Index);
    Assert.Equal(uint.MaxValue, final.Generation);
    table.Publish(final, new EntityLocation(2, 0));
    table.Destroy(final.Index, final.Generation);

    Assert.NotEqual(first.Index, table.Reserve().Index);
    Assert.Equal(0u, table.AliveCount);
  }

  [Fact]
  public void Move_updates_only_location_and_preserves_generation_and_counts() {
    var table = new EntityTable();
    var reservation = table.Reserve();
    table.Publish(reservation, new EntityLocation(1, 2));
    var before = table.ReadSlot(reservation.Index);
    table.Move(reservation.Index, reservation.Generation, new EntityLocation(uint.MaxValue, uint.MaxValue));

    var moved = table.ReadSlot(reservation.Index);
    Assert.Equal(before.Generation, moved.Generation);
    Assert.Equal(before.NextFree, moved.NextFree);
    Assert.True(table.TryLocate(reservation.Index, reservation.Generation, out var location));
    Assert.Equal(new EntityLocation(uint.MaxValue, uint.MaxValue), location);
    Assert.Equal(1u, table.AliveCount);
    Assert.Equal(1u, table.AllocatedSlotCount);
    Assert.Equal(1, table.PageCount);
    Assert.Throws<InvalidOperationException>(() => table.Move(reservation.Index, 2, new EntityLocation(3, 4)));
    Assert.Throws<InvalidOperationException>(() => table.Destroy(reservation.Index, 2));
    Assert.Equal(moved, table.ReadSlot(reservation.Index));
  }

  [Theory]
  [InlineData(0u, 0u)]
  [InlineData(0u, 2u)]
  [InlineData(1u, 1u)]
  [InlineData(4096u, 1u)]
  [InlineData(uint.MaxValue, 1u)]
  public void Invalid_lookup_and_mutations_preserve_live_state(uint index, uint generation) {
    var table = new EntityTable();
    var live = table.Reserve();
    table.Publish(live, new EntityLocation(1, 2));
    var snapshot = table.ReadSlot(live.Index);

    Assert.False(table.TryLocate(index, generation, out var location));
    Assert.Equal(default, location);
    Assert.Throws<InvalidOperationException>(() => table.Move(index, generation, new EntityLocation(3, 4)));
    Assert.Throws<InvalidOperationException>(() => table.Destroy(index, generation));
    Assert.Throws<InvalidOperationException>(()
      => table.Publish(new EntityReservation(index, generation), new EntityLocation(3, 4)));
    Assert.Throws<InvalidOperationException>(() => table.Cancel(new EntityReservation(index, generation)));
    Assert.Equal(snapshot, table.ReadSlot(live.Index));
    Assert.Equal(1u, table.AliveCount);
    Assert.Equal(1u, table.AllocatedSlotCount);
    Assert.Equal(1, table.PageCount);
  }

  [Fact]
  public void Published_reservation_cannot_be_published_or_canceled_again() {
    var table = new EntityTable();
    var reservation = table.Reserve();
    table.Publish(reservation, new EntityLocation(1, 2));
    var snapshot = table.ReadSlot(reservation.Index);

    Assert.Throws<InvalidOperationException>(() => table.Publish(reservation, new EntityLocation(3, 4)));
    Assert.Throws<InvalidOperationException>(() => table.Cancel(reservation));
    Assert.Equal(snapshot, table.ReadSlot(reservation.Index));
    Assert.Equal(1u, table.AliveCount);
    Assert.Equal(1u, table.AllocatedSlotCount);
  }

  [Fact]
  public void Zero_chunk_is_rejected_without_consuming_reservation_or_moving_entity() {
    var table = new EntityTable();
    var reservation = table.Reserve();
    var reserved = table.ReadSlot(reservation.Index);
    Assert.Throws<ArgumentException>(() => table.Publish(reservation, new EntityLocation(0, 4)));
    Assert.Equal(reserved, table.ReadSlot(reservation.Index));
    Assert.Equal(0u, table.AliveCount);
    table.Publish(reservation, new EntityLocation(1, 2));
    var published = table.ReadSlot(reservation.Index);

    Assert.Throws<ArgumentException>(()
      => table.Move(reservation.Index, reservation.Generation, new EntityLocation(0, 4)));
    Assert.Equal(published, table.ReadSlot(reservation.Index));
    Assert.Equal(1u, table.AliveCount);
  }

  [Theory]
  [InlineData(1u)]
  [InlineData(4095u)]
  [InlineData(4096u)]
  [InlineData(uint.MaxValue)]
  public void Read_slot_rejects_unallocated_indices_even_within_an_existing_page(uint index) {
    var table = new EntityTable();
    table.Reserve();

    Assert.Throws<ArgumentOutOfRangeException>(() => table.ReadSlot(index));
    Assert.Equal(0u, table.AliveCount);
    Assert.Equal(1u, table.AllocatedSlotCount);
    Assert.Equal(1, table.PageCount);
  }
}

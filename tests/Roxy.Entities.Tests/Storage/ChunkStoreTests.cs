// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.CompilerServices;
using Roxy.Entities.Diagnostics;
using Roxy.Entities.Storage;
using Roxy.Entities.Tests.Fixtures;

namespace Roxy.Entities.Tests.Storage;

public sealed class ChunkStoreTests {
  [Fact]
  public void Aborted_append_frees_its_unpublished_payload() {
    var runtime = CreateRuntime();
    var archetypes = new ArchetypeRegistry(runtime.Components);
    var empty = archetypes.GetOrCreate([]);
    var allocator = new TrackingNativeAllocator();
    var faults = new PreparationFaults();
    using var store = new ChunkStore(allocator, faults);

    {
      using var append = store.PrepareAppend(empty);
      Assert.Equal(0, append.Row);
      Assert.Equal(1, allocator.ActiveBlocks);
    }
    Assert.Equal(0, allocator.ActiveBlocks);
  }

  [Fact]
  [SuppressMessage("ReSharper", "DisposeOnUsingVariable",
    Justification =
      "Early disposal tests ownership transfer and final release; using prevents native leaks if assertions fail.")]
  public void Published_append_transfers_payload_to_store() {
    var empty = new ArchetypeRegistry(CreateRuntime().Components).GetOrCreate([]);
    var allocator = new TrackingNativeAllocator();
    using var store = new ChunkStore(allocator, new PreparationFaults());
    using var append = store.PrepareAppend(empty);
    var entity = new Entity(1, 0, 1);
    append.Publish(entity);
    append.Dispose();
    Assert.Equal(entity, store.Resolve(append.Chunk.Id).ReadEntity(0));
    Assert.Equal(1, allocator.ActiveBlocks);
    store.Dispose();
    Assert.Equal(0, allocator.ActiveBlocks);
    Assert.Equal(1, allocator.FreeCalls);
  }

  [Fact]
  [SuppressMessage("ReSharper", "DisposeOnUsingVariable",
    Justification = "Abort and repeated disposal must precede a new reservation; using protects cleanup on failure.")]
  public void Aborted_copies_do_not_consume_ids_or_cancel_new_reservations() {
    var empty = Empty();
    var allocator = new TrackingNativeAllocator();
    using var store = new ChunkStore(allocator, new PreparationFaults());
    using var aborted = store.PrepareAppend(empty);
    var copy = aborted;
    var proposedId = aborted.Chunk.Id;
    aborted.Dispose();
    aborted.Dispose();
    using var current = store.PrepareAppend(empty);
    copy.Dispose();
    Assert.Throws<InvalidOperationException>(() => copy.Publish(new Entity(1, 9, 1)));
    Assert.Equal(1, allocator.ActiveBlocks);
    Assert.Equal(proposedId, current.Chunk.Id);
    Assert.Equal(0, current.Chunk.Count);
    current.Publish(new Entity(1, 0, 1));
    Assert.Equal(1, store.Count);
    Assert.Equal(16384, store.ActivePayloadBytes);
    Assert.Equal(16384, store.PeakPayloadBytes);
    Assert.Equal(2, store.GrowthEvents);
  }

  [Fact]
  public void Double_publish_and_published_copy_disposal_do_not_mutate_storage() {
    using var store = new ChunkStore(new TrackingNativeAllocator(), new PreparationFaults());
    using var append = store.PrepareAppend(Empty());
    var copy = append;
    var entity = new Entity(1, 0, 1);
    append.Publish(entity);
    copy.Dispose();
    Assert.Throws<InvalidOperationException>(() => copy.Publish(new Entity(1, 99, 1)));
    Assert.Equal(1, append.Chunk.Count);
    Assert.Equal(entity, append.Chunk.ReadEntity(0));
    Assert.Equal(16384, store.ActivePayloadBytes);
  }

  [Fact]
  public void Simultaneous_appends_are_rejected_without_allocating_or_stealing_ownership() {
    var allocator = new TrackingNativeAllocator();
    using var store = new ChunkStore(allocator, new PreparationFaults());
    var empty = Empty();
    using var first = store.PrepareAppend(empty);
    Assert.Throws<InvalidOperationException>(() => store.PrepareAppend(empty));
    Assert.Equal(1, allocator.AllocateCalls);
    first.Publish(new Entity(1, 0, 1));
    using var second = store.PrepareAppend(empty);
    Assert.Throws<InvalidOperationException>(() => store.PrepareAppend(empty));
    second.Publish(new Entity(1, 1, 1));
    Assert.Equal(2, first.Chunk.Count);
  }

  [Fact]
  [SuppressMessage("ReSharper", "DisposeOnUsingVariable",
    Justification =
      "The old reservation must be aborted before replacement; using remains a failure-path cleanup guard.")]
  public void Existing_chunk_append_uses_no_new_managed_owner_and_old_copies_cannot_abort_it() {
    var allocator = new TrackingNativeAllocator();
    using var store = new ChunkStore(allocator, new PreparationFaults());
    var empty = Empty();
    using var first = store.PrepareAppend(empty);
    first.Publish(new Entity(1, 0, 1));
    using var aborted = store.PrepareAppend(empty);
    var copy = aborted;
    aborted.Dispose();
    var before = GC.GetAllocatedBytesForCurrentThread();
    using var current = store.PrepareAppend(empty);
    copy.Dispose();
    current.Publish(new Entity(1, 1, 1));
    var after = GC.GetAllocatedBytesForCurrentThread();
    Assert.Equal(before, after);
    Assert.Same(first.Chunk, current.Chunk);
    Assert.Equal(1, current.Row);
    Assert.Equal(1, allocator.AllocateCalls);
    Assert.Throws<InvalidOperationException>(() => copy.Publish(new Entity(1, 2, 1)));
    Assert.Equal(new Entity(1, 1, 1), current.Chunk.ReadEntity(1));
  }

  [Fact]
  public void New_chunk_publication_does_not_allocate_or_visit_preparation_failpoints() {
    var faults = new PreparationFaults();
    using var store = new ChunkStore(new TrackingNativeAllocator(), faults);
    using var append = store.PrepareAppend(Empty());
    faults.Arm(PreparationStage.TargetAppend);
    var before = GC.GetAllocatedBytesForCurrentThread();
    append.Publish(new Entity(1, 0, 1));
    var after = GC.GetAllocatedBytesForCurrentThread();
    Assert.Equal(before, after);
    Assert.Equal(1, store.Count);
    Assert.Throws<OutOfMemoryException>(() => store.PrepareAppend(append.Chunk.Archetype));
  }

  [Fact]
  public void A_full_chunk_leaves_nonfull_and_removal_makes_it_available_again() {
    var empty = Empty();
    using var store = new ChunkStore(new TrackingNativeAllocator(), new PreparationFaults());
    var full = Fill(store, empty);
    Assert.Empty(empty.NonFullChunks);
    Assert.Equal(-1, full.NonFullIndex);
    using var next = store.PrepareAppend(empty);
    next.Publish(new Entity(1, 5000, 1));
    Assert.NotSame(full, next.Chunk);
    store.PrepareRemoval(full);
    var before = GC.GetAllocatedBytesForCurrentThread();
    var moved = full.RemoveAt(0);
    store.PublishRemoval(full);
    var after = GC.GetAllocatedBytesForCurrentThread();
    Assert.Equal(before, after);
    Assert.Equal(new Entity(1, (uint)empty.Layout.Capacity - 1, 1), moved);
    Assert.Equal(1, full.NonFullIndex);
    using var replacement = store.PrepareAppend(empty);
    Assert.Same(full, replacement.Chunk);
    replacement.Publish(new Entity(1, 6000, 1));
    Assert.Equal(-1, full.NonFullIndex);
    Assert.Single(empty.NonFullChunks);
  }

  [Fact]
  public void Empty_chunk_removal_swapbacks_both_lists_and_recycles_id_not_descriptor() {
    var empty = Empty();
    var allocator = new TrackingNativeAllocator();
    using var store = new ChunkStore(allocator, new PreparationFaults());
    var first = Fill(store, empty);
    var middle = Fill(store, empty);
    var last = Fill(store, empty);
    RemoveLast(store, first);
    RemoveLast(store, middle);
    RemoveLast(store, last);
    Assert.Equal(0, first.NonFullIndex);
    Assert.Equal(1, middle.NonFullIndex);
    Assert.Equal(2, last.NonFullIndex);
    while (middle.Count != 0) RemoveLast(store, middle);
    Assert.Equal(1, last.ArchetypeIndex);
    Assert.Equal(1, last.NonFullIndex);
    Assert.Same(last, empty.Chunks[1]);
    Assert.Same(last, empty.NonFullChunks[1]);
    Assert.Equal(-1, middle.ArchetypeIndex);
    Assert.Equal(-1, middle.NonFullIndex);
    Assert.True(middle.Payload.IsDisposed);
    Assert.Throws<InvalidOperationException>(() => store.Resolve(middle.Id));
    Assert.Equal(2, allocator.ActiveBlocks);

    // Fill the remaining holes, then the next chunk uses the recycled ID.
    using (var append = store.PrepareAppend(empty)) {
      append.Publish(new Entity(1, 7000, 1));
    }

    using (var append = store.PrepareAppend(empty)) {
      append.Publish(new Entity(1, 7001, 1));
    }

    using var recycled = store.PrepareAppend(empty);
    recycled.Publish(new Entity(1, 7002, 1));
    Assert.Equal(middle.Id, recycled.Chunk.Id);
    Assert.NotSame(middle, recycled.Chunk);
    Assert.Same(recycled.Chunk, store.Resolve(middle.Id));
    Assert.Throws<ArgumentException>(() => store.PrepareRemoval(middle));
    Assert.Throws<ArgumentException>(() => store.PublishRemoval(middle));
  }

  [Fact]
  public unsafe void Swapback_copies_every_data_column_and_entity_but_tags_have_no_column() {
    var runtime = CreateRuntime();
    var components = runtime.Components;
    var archetype = new ArchetypeRegistry(components).GetOrCreate([
      components.Resolve<Position>().Id, components.Resolve<Health>().Id,
      components.Resolve<Player>().Id
    ]);
    using var store = new ChunkStore(new TrackingNativeAllocator(), new PreparationFaults());
    for (var row = 0; row < 3; row++) {
      using var append = store.PrepareAppend(archetype);
      foreach (var column in archetype.Layout.Columns)
        new Span<byte>((void*)append.Chunk.AddressOf(column, append.Row), column.ElementSize).Fill((byte)(10 + row));
      append.Publish(new Entity(1, (uint)row, 1));
    }

    var chunk = archetype.Chunks[0];
    Assert.Equal(2, archetype.Layout.Columns.Length);
    store.PrepareRemoval(chunk);
    Assert.Equal(new Entity(1, 2, 1), chunk.RemoveAt(1));
    store.PublishRemoval(chunk);
    Assert.Equal(new Entity(1, 2, 1), chunk.ReadEntity(1));
    foreach (var column in archetype.Layout.Columns) {
      var bytes = new ReadOnlySpan<byte>((void*)chunk.AddressOf(column, 1), column.ElementSize);
      foreach (var value in bytes) Assert.Equal((byte)12, value);
      Assert.Equal((byte)10, Unsafe.Read<byte>((void*)chunk.AddressOf(column, 0)));
    }

    store.PrepareRemoval(chunk);
    Assert.Equal(default, chunk.RemoveAt(1));
    store.PublishRemoval(chunk);
    Assert.Equal(1, chunk.Count);
    Assert.Throws<ArgumentOutOfRangeException>(() => chunk.ReadEntity(1));
  }

  [Theory]
  [InlineData(3)] // ChunkMetadata
  [InlineData(4)] // NativePayload
  [InlineData(5)] // AfterNativePayload
  [InlineData(6)] // TargetAppend
  public void Each_append_preparation_failure_preserves_storage_and_allows_retry(int stageValue) {
    var stage = (PreparationStage)stageValue;
    var faults = new PreparationFaults();
    var allocator = new TrackingNativeAllocator();
    using var store = new ChunkStore(allocator, faults);
    var empty = Empty();
    var full = Fill(store, empty);
    faults.Arm(stage);
    Assert.Throws<OutOfMemoryException>(() => store.PrepareAppend(empty));
    Assert.Equal(1, store.Count);
    Assert.Equal(1, allocator.ActiveBlocks);
    Assert.Equal(16384, store.ActivePayloadBytes);
    Assert.Equal(stage == PreparationStage.AfterNativePayload ? 32768 : 16384, store.PeakPayloadBytes);
    Assert.Equal(stage == PreparationStage.AfterNativePayload ? 2 : 1, store.GrowthEvents);
    Assert.Equal(new Entity(1, 0, 1), full.ReadEntity(0));
    Assert.Single(empty.Chunks);
    using var retry = store.PrepareAppend(empty);
    Assert.Equal(2u, retry.Chunk.Id);
    retry.Publish(new Entity(1, 9000, 1));
    Assert.Equal(2, store.Count);
  }

  [Fact]
  public void Native_allocation_failure_is_retryable_without_consuming_id_or_recording_growth() {
    var allocator = new TrackingNativeAllocator();
    allocator.FailNextAllocation();
    using var store = new ChunkStore(allocator, new PreparationFaults());
    var empty = Empty();
    Assert.Throws<OutOfMemoryException>(() => store.PrepareAppend(empty));
    Assert.Equal(0, store.ActivePayloadBytes);
    Assert.Equal(0, store.PeakPayloadBytes);
    Assert.Equal(0, store.GrowthEvents);
    Assert.Empty(empty.Chunks);
    using var retry = store.PrepareAppend(empty);
    Assert.Equal(1u, retry.Chunk.Id);
    retry.Publish(new Entity(1, 0, 1));
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void Allocation_counter_overflow_checks_all_new_values_before_mutating_any(bool overflowGrowth) {
    var allocator = new TrackingNativeAllocator();
    using var store = new ChunkStore(allocator, new PreparationFaults());
    var property = typeof(ChunkStore).GetProperty(
      overflowGrowth ? nameof(ChunkStore.GrowthEvents) : nameof(ChunkStore.ActivePayloadBytes),
      BindingFlags.Instance | BindingFlags.NonPublic)!;
    property.SetValue(store, long.MaxValue);
    var empty = Empty();
    Assert.Throws<OverflowException>(() => store.PrepareAppend(empty));
    Assert.Equal(overflowGrowth ? 0 : long.MaxValue, store.ActivePayloadBytes);
    Assert.Equal(overflowGrowth ? long.MaxValue : 0, store.GrowthEvents);
    Assert.Equal(0, store.PeakPayloadBytes);
    Assert.Equal(0, store.Count);
    Assert.Equal(0, allocator.ActiveBlocks);
    Assert.Equal(1, allocator.FreeCalls);
    property.SetValue(store, 0L);
    using var retry = store.PrepareAppend(empty);
    Assert.Equal(1u, retry.Chunk.Id);
    retry.Publish(new Entity(1, 0, 1));
  }

  [Fact]
  public void Source_removal_failure_precedes_count_mutation_and_allows_retry() {
    var faults = new PreparationFaults();
    using var store = new ChunkStore(new TrackingNativeAllocator(), faults);
    var chunk = Fill(store, Empty());
    var count = chunk.Count;
    faults.Arm(PreparationStage.SourceRemoval);
    Assert.Throws<OutOfMemoryException>(() => store.PrepareRemoval(chunk));
    Assert.Equal(count, chunk.Count);
    Assert.Empty(chunk.Archetype.NonFullChunks);
    RemoveLast(store, chunk);
    Assert.Equal(count - 1, chunk.Count);
    Assert.Single(chunk.Archetype.NonFullChunks);
  }

  [Fact]
  public void Stale_row_is_rejected_before_entity_write() {
    using var store = new ChunkStore(new TrackingNativeAllocator(), new PreparationFaults());
    using var append = store.PrepareAppend(Empty());
    append.Chunk.WriteEntity(0, new Entity(1, 7, 1));
    append.Chunk.Count = 1;
    Assert.Throws<InvalidOperationException>(() => append.Publish(new Entity(1, 8, 1)));
    Assert.Equal(new Entity(1, 7, 1), append.Chunk.ReadEntity(0));
    Assert.Equal(0, store.Count);
  }

  [Fact]
  [SuppressMessage("ReSharper", "DisposeOnUsingVariable",
    Justification =
      "Explicit disposal verifies pending ownership, invalidation and idempotence; using guards native cleanup.")]
  public void Store_disposal_frees_published_and_pending_payloads_once_and_invalidates_reservations() {
    var runtime = CreateRuntime();
    var registry = new ArchetypeRegistry(runtime.Components);
    var empty = registry.GetOrCreate([]);
    var health = registry.GetOrCreate([runtime.Components.Resolve<Health>().Id]);
    var allocator = new TrackingNativeAllocator();
    using var store = new ChunkStore(allocator, new PreparationFaults());
    using (var first = store.PrepareAppend(empty)) {
      first.Publish(new Entity(1, 0, 1));
    }

    using var pending = store.PrepareAppend(health);
    Assert.Equal(2, allocator.ActiveBlocks);
    Assert.Equal(32768, store.ActivePayloadBytes);
    store.Dispose();
    store.Dispose();
    pending.Dispose();
    Assert.Equal(0, store.ActivePayloadBytes);
    Assert.Equal(32768, store.PeakPayloadBytes);
    Assert.Equal(0, store.Count);
    Assert.Equal(0, allocator.ActiveBlocks);
    Assert.Equal(2, allocator.FreeCalls);
    Assert.Empty(empty.Chunks);
    Assert.Empty(empty.NonFullChunks);
    Assert.Empty(health.Chunks);
    Assert.Throws<ObjectDisposedException>(() => pending.Publish(new Entity(1, 1, 1)));
    Assert.Throws<ObjectDisposedException>(() => store.PrepareAppend(empty));
    Assert.Throws<ObjectDisposedException>(() => store.Resolve(1));
  }

  [Fact]
  [SuppressMessage("ReSharper", "DisposeOnUsingVariable",
    Justification =
      "The pending reservation is deliberately disposed after its store to test single release; using guards cleanup.")]
  public void Store_disposal_of_pending_existing_append_does_not_double_free() {
    var allocator = new TrackingNativeAllocator();
    using var store = new ChunkStore(allocator, new PreparationFaults());
    var empty = Empty();
    using (var first = store.PrepareAppend(empty)) {
      first.Publish(new Entity(1, 0, 1));
    }

    using var pending = store.PrepareAppend(empty);
    store.Dispose();
    pending.Dispose();
    Assert.Equal(1, allocator.FreeCalls);
    Assert.Equal(0, store.ActivePayloadBytes);
  }

  [Fact]
  public void Cross_store_archetype_and_descriptor_use_is_rejected() {
    var allocator = new TrackingNativeAllocator();
    using var first = new ChunkStore(allocator, new PreparationFaults());
    using var second = new ChunkStore(allocator, new PreparationFaults());
    var empty = Empty();
    using var left = first.PrepareAppend(empty);
    left.Publish(new Entity(1, 0, 1));
    using var right = second.PrepareAppend(Empty());
    right.Publish(new Entity(2, 0, 1));
    Assert.Throws<ArgumentException>(() => second.PrepareAppend(empty));
    Assert.Throws<ArgumentException>(() => second.PrepareRemoval(left.Chunk));
    Assert.Throws<ArgumentException>(() => second.PublishRemoval(left.Chunk));
    Assert.Equal(2, allocator.ActiveBlocks);
    Assert.Equal(1, left.Chunk.Count);
    Assert.Equal(1, right.Chunk.Count);
  }

  [Fact]
  public void Default_reservation_is_safe_to_dispose_but_not_publish_and_zero_id_is_invalid() {
    default(AppendReservation).Dispose();
    Assert.Throws<InvalidOperationException>(() => default(AppendReservation).Publish(default));
    using var store = new ChunkStore(new TrackingNativeAllocator(), new PreparationFaults());
    Assert.Throws<InvalidOperationException>(() => store.Resolve(0));
    Assert.Throws<InvalidOperationException>(() => store.Resolve(1));
  }

  private static Archetype Empty()
    => new ArchetypeRegistry(CreateRuntime().Components).GetOrCreate([]);

  private static ChunkDescriptor Fill(ChunkStore store, Archetype archetype) {
    ChunkDescriptor? chunk = null;
    for (var row = 0; row < archetype.Layout.Capacity; row++) {
      using var append = store.PrepareAppend(archetype);
      chunk = append.Chunk;
      append.Publish(new Entity(1, (uint)row, 1));
    }

    return chunk!;
  }

  private static void RemoveLast(ChunkStore store, ChunkDescriptor chunk) {
    store.PrepareRemoval(chunk);
    Assert.Equal(default, chunk.RemoveAt(chunk.Count - 1));
    store.PublishRemoval(chunk);
  }
}

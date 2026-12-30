// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Diagnostics;
using Roxy.Entities.Storage;
using Roxy.Entities.Tests.Fixtures;

namespace Roxy.Entities.Tests.Storage;

/// <summary>Rows reserved for several archetypes and occupied together.</summary>
public sealed class RowReservationTests {
  private readonly TrackingNativeAllocator _allocator = new();
  private readonly PreparationFaults _faults = new();
  private readonly Archetype _first;
  private readonly List<ChunkRows> _rows = [];
  private readonly Archetype _second;

  public RowReservationTests() {
    var components = CreateRuntime().Components;
    var archetypes = new ArchetypeRegistry(components);
    _first = archetypes.GetOrCreate([components.Resolve<Health>().Id]);
    _second = archetypes.GetOrCreate([components.Resolve<Health>().Id, components.Resolve<Position>().Id]);
  }

  [Fact]
  public void Reserved_rows_are_occupied_only_when_published() {
    using var store = new ChunkStore(_allocator, _faults);
    var (first, second) = (_first.Layout.Capacity, _second.Layout.Capacity);
    store.ReserveRows(_first, first + 3, _rows);
    store.ReserveRows(_second, 2 * second, _rows);
    Assert.Equal((0, 4), (store.Count, _allocator.ActiveBlocks));
    Assert.Empty(_first.Chunks);
    Assert.Empty(_second.Chunks);

    store.PublishRows(_rows);

    Assert.Equal([first, 3, second, second], _rows.Select(static rows => rows.Chunk.Count));
    Assert.Equal([first, 3, second, second], _rows.Select(static rows => rows.Count));
    // Every chunk is found by its own ID, though several were reserved before any was published.
    Assert.Equal([1u, 2u, 3u, 4u], _rows.Select(static rows => rows.Chunk.Id));
    Assert.All(_rows, rows => Assert.Same(rows.Chunk, store.Resolve(rows.Chunk.Id)));
    Assert.Equal([_rows[1].Chunk], _first.NonFullChunks);
    Assert.Empty(_second.NonFullChunks);
  }

  [Fact]
  public void Chunks_with_room_come_first() {
    using var store = new ChunkStore(_allocator, _faults);
    store.AppendRows(_first, 5, _rows);
    store.AppendRows(_second, 7, _rows);
    _rows.Clear();
    var (first, second) = (_first.Layout.Capacity, _second.Layout.Capacity);

    store.ReserveRows(_first, first, _rows);
    store.ReserveRows(_second, 1, _rows);
    Assert.Equal([(5, first - 5), (0, 5), (7, 1)], _rows.Select(static rows => (rows.First, rows.Count)));
    store.PublishRows(_rows);

    Assert.Equal([first, 5], _first.Chunks.Select(static chunk => chunk.Count));
    Assert.Equal([8], _second.Chunks.Select(static chunk => chunk.Count));
    Assert.InRange(8, 1, second - 1);
  }

  [Fact]
  public void Ids_of_freed_chunks_are_used_before_new_ones() {
    using var store = new ChunkStore(_allocator, _faults);
    store.AppendRows(_first, 3 * _first.Layout.Capacity, _rows);
    var freed = _rows.Take(2).Select(static rows => rows.Chunk).ToArray();
    store.PrepareRemovals(_first, 2, 2);
    foreach (var chunk in freed) {
      chunk.Count = 0;
      store.PublishRemoval(chunk);
    }

    _rows.Clear();
    store.ReserveRows(_first, 1, _rows);
    store.ReserveRows(_second, 2 * _second.Layout.Capacity, _rows);
    store.PublishRows(_rows);

    Assert.Equal([2u, 1u, 4u], _rows.Select(static rows => rows.Chunk.Id));
    Assert.All(_rows, rows => Assert.Same(rows.Chunk, store.Resolve(rows.Chunk.Id)));
    Assert.Equal((4, 4), (store.Count, _allocator.ActiveBlocks));
  }

  [Fact]
  public void Giving_up_frees_the_chunks_of_every_archetype() {
    using var store = new ChunkStore(_allocator, _faults);
    store.ReserveRows(_first, 2 * _first.Layout.Capacity, _rows);
    _faults.Arm(PreparationStage.AfterNativePayload, 2);
    Assert.Throws<OutOfMemoryException>(() => store.ReserveRows(_second, 2 * _second.Layout.Capacity, _rows));
    _faults.Disarm();
    // The chunk that failed is freed already, and the others wait for the caller.
    Assert.Equal(3, _allocator.ActiveBlocks);

    store.CancelRows();
    store.CancelRows();
    Assert.Equal((0, 0), (store.Count, _allocator.ActiveBlocks));

    store.AppendRows(_second, 1, _rows);
    Assert.Equal(1u, Assert.Single(_rows).Chunk.Id);
  }

  [Fact]
  public void A_failed_append_occupies_nothing() {
    using var store = new ChunkStore(_allocator, _faults);
    store.AppendRows(_first, 1, _rows);
    _faults.Arm(PreparationStage.NativePayload, 3);
    Assert.Throws<OutOfMemoryException>(() => store.AppendRows(_first, 4 * _first.Layout.Capacity, _rows));
    _faults.Disarm();
    Assert.Equal((1, 1, 1), (store.Count, _allocator.ActiveBlocks, _first.Chunks[0].Count));
  }
}

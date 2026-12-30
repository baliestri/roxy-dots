// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using Roxy.Entities.Diagnostics;
using Roxy.Entities.Memory;
using Roxy.Entities.Registration;

namespace Roxy.Entities.Storage;

internal sealed partial class ChunkStore : IDisposable {
  private readonly INativeAllocator _allocator;
  private readonly List<ChunkDescriptor?> _chunks = [null];
  private readonly PreparationFaults _faults;
  private readonly List<uint> _freeIds = [];
  private bool _disposed;
  private ulong _generation;
  private ChunkDescriptor? _pendingChunk;
  private ChunkReservation? _pendingOwner;

  internal ChunkStore(INativeAllocator allocator, PreparationFaults faults) {
    ArgumentNullException.ThrowIfNull(allocator);
    ArgumentNullException.ThrowIfNull(faults);
    _allocator = allocator;
    Buffers = new BufferMemory(allocator);
    _faults = faults;
  }

  /// <summary>The memory of the buffers that outgrew the chunks of this store.</summary>
  internal BufferMemory Buffers { get; }

  internal int Count { get; private set; }
  internal long ActivePayloadBytes { get; private set; }
  internal long PeakPayloadBytes { get; private set; }
  internal long GrowthEvents { get; private set; }

  internal IReadOnlyList<ChunkDescriptor> ActiveChunks {
    get
    {
      ObjectDisposedException.ThrowIf(_disposed, this);
      var active = new List<ChunkDescriptor>(Count);
      foreach (var chunk in _chunks)
        if (chunk is not null) {
          active.Add(chunk);
        }

      return active.AsReadOnly();
    }
  }

  public void Dispose() {
    if (_disposed) {
      return;
    }

    AbortAppend(_generation);
    for (var index = 1; index < _chunks.Count; index++) {
      if (_chunks[index] is not { } chunk) {
        continue;
      }

      if (chunk.Archetype.Layout.BufferColumns.Length != 0) {
        for (var row = 0; row < chunk.Count; row++) ReleaseBuffers(chunk, row, default);
      }

      chunk.Archetype.RemoveChunk(chunk);
      _chunks[index] = null;
      ReleasePayload(chunk.Payload);
    }

    Count = 0;
    _freeIds.Clear();
    _disposed = true;
  }

  internal AppendReservation PrepareAppend(Archetype archetype) {
    ObjectDisposedException.ThrowIf(_disposed, this);
    ArgumentNullException.ThrowIfNull(archetype);
    if (_pendingChunk is not null) {
      throw new InvalidOperationException("Only one append may be pending in a store.");
    }

    var generation = checked(_generation + 1);
    archetype.BindChunks(this);
    _faults.Before(PreparationStage.TargetAppend);
    ChunkDescriptor chunk;
    ChunkReservation? owner = null;
    if (archetype.NonFullChunks.Count != 0) {
      chunk = archetype.NonFullChunks[^1];
    }
    else {
      _faults.Before(PreparationStage.ChunkMetadata);
      var proposedId = _freeIds.Count == 0 ? checked((uint)_chunks.Count) : _freeIds[^1];
      _chunks.EnsureCapacity(checked(_chunks.Count + 1));
      archetype.Chunks.EnsureCapacity(checked(archetype.Chunks.Count + 1));
      archetype.NonFullChunks.EnsureCapacity(checked(archetype.NonFullChunks.Count + 1));
      _faults.Before(PreparationStage.NativePayload);
      owner = PrepareChunk(archetype, proposedId);
      chunk = owner.Chunk;
    }

    _generation = generation;
    _pendingChunk = chunk;
    _pendingOwner = owner;
    return new AppendReservation(this, generation, chunk, chunk.Count);
  }

  [SuppressMessage("ReSharper", "ParameterOnlyUsedForPreconditionCheck.Global",
    Justification =
      "The generation is an authorization check: stale reservation copies must fail before any payload write.")]
  internal void PublishAppend(ulong generation, ChunkDescriptor chunk, int row, Entity entity) {
    ObjectDisposedException.ThrowIf(_disposed, this);
    if (_pendingChunk is null ||
        generation != _generation ||
        !ReferenceEquals(chunk, _pendingChunk) ||
        row != chunk.Count ||
        row >= chunk.Archetype.Layout.Capacity ||
        _pendingOwner is { IsPending: false }) {
      throw new InvalidOperationException("Append reservation is no longer active.");
    }

    var freeIndex = -1;
    if (_pendingOwner is not null &&
        chunk.Id < (uint)_chunks.Count) {
      freeIndex = _freeIds.IndexOf(chunk.Id);
      if (freeIndex < 0 ||
          _chunks[(int)chunk.Id] is not null) {
        throw new InvalidOperationException("Proposed chunk ID is no longer available.");
      }
    }

    // All capacity and ownership checks precede the first payload write.
    chunk.WriteEntity(row, entity);
    if (_pendingOwner is not null) {
      _pendingOwner.Transfer();
      if (freeIndex < 0) {
        _chunks.Add(chunk);
      }
      else {
        _freeIds[freeIndex] = _freeIds[^1];
        _freeIds.RemoveAt(_freeIds.Count - 1);
        _chunks[(int)chunk.Id] = chunk;
      }

      chunk.Archetype.AddChunk(chunk);
      Count++;
    }

    chunk.Count++;
    if (chunk.Count == chunk.Archetype.Layout.Capacity) {
      chunk.Archetype.RemoveNonFull(chunk);
    }

    _pendingChunk = null;
    _pendingOwner = null;
  }

  internal void AbortAppend(ulong generation) {
    if (_pendingChunk is null ||
        generation != _generation) {
      return;
    }

    var owner = _pendingOwner;
    _pendingChunk = null;
    _pendingOwner = null;
    owner?.Dispose();
  }

  internal void PrepareRemoval(ChunkDescriptor chunk) {
    Validate(chunk);
    if (chunk.Count == 0) {
      throw new InvalidOperationException("Chunk has no occupied row to remove.");
    }

    _faults.Before(PreparationStage.SourceRemoval);
    chunk.Archetype.NonFullChunks.EnsureCapacity(checked(chunk.Archetype.NonFullChunks.Count + 1));
    _freeIds.EnsureCapacity(checked(_freeIds.Count + 1));
  }

  /// <summary>
  ///   Does what <see cref="PrepareRemoval" /> does, for rows of <paramref name="chunks" /> chunks of an archetype, among
  ///   <paramref name="total" /> chunks of any archetype that lose rows before anything else is prepared.
  /// </summary>
  internal void PrepareRemovals(Archetype archetype, int chunks, int total) {
    ObjectDisposedException.ThrowIf(_disposed, this);
    _faults.Before(PreparationStage.SourceRemoval);
    archetype.NonFullChunks.EnsureCapacity(checked(archetype.NonFullChunks.Count + chunks));
    _freeIds.EnsureCapacity(checked(_freeIds.Count + total));
  }

  internal void PublishRemoval(ChunkDescriptor chunk) {
    Validate(chunk);
    if (chunk.Count == 0) {
      chunk.Archetype.RemoveChunk(chunk);
      _chunks[(int)chunk.Id] = null;
      _freeIds.Add(chunk.Id);
      Count--;
      ReleasePayload(chunk.Payload);
    }
    else {
      chunk.Archetype.AddNonFull(chunk);
    }
  }

  /// <summary>
  ///   Frees what the buffers of a row have outside the chunk and leaves them empty. The row is about to go, and nothing
  ///   else knows of that memory.
  /// </summary>
  internal void ReleaseBuffers(ChunkDescriptor chunk, int row) {
    // Most archetypes have no buffers, and every entity that is destroyed asks.
    if (chunk.Archetype.Layout.BufferColumns.Length != 0) {
      ReleaseBuffers(chunk, row, default);
    }
  }

  /// <summary>
  ///   Does what <see cref="ReleaseBuffers(ChunkDescriptor, int)" /> does, for the buffers that did not move with the row
  ///   to an entity of <paramref name="destination" />.
  /// </summary>
  internal unsafe void ReleaseBuffersLeftBy(ChunkDescriptor chunk, int row, Archetype destination) {
    foreach (ref readonly var column in chunk.Archetype.Layout.BufferColumns)
      if (!destination.Contains(column.Id)) {
        Buffers.Release(chunk.BufferAt(in column, row), column.ElementSize);
      }
  }

  /// <summary>Does what <see cref="ReleaseBuffers(ChunkDescriptor, int)" /> does, for one component, if it is a buffer.</summary>
  internal void ReleaseBuffer(ChunkDescriptor chunk, int row, in RegisteredComponent component) {
    if (component.IsBuffer) {
      ReleaseBuffers(chunk, row, component.Id);
    }
  }

  // The default identifier belongs to no component and stands for all of them.
  private unsafe void ReleaseBuffers(ChunkDescriptor chunk, int row, ComponentTypeId only) {
    foreach (ref readonly var column in chunk.Archetype.Layout.BufferColumns)
      if (only == default ||
          column.Id == only) {
        Buffers.Release(chunk.BufferAt(in column, row), column.ElementSize);
      }
  }

  internal ChunkDescriptor Resolve(uint id) {
    ObjectDisposedException.ThrowIf(_disposed, this);
    if (id == 0 ||
        id >= (uint)_chunks.Count ||
        _chunks[(int)id] is not { } chunk) {
      throw new InvalidOperationException("Chunk ID is not active.");
    }

    return chunk;
  }

  private static unsafe void ClearBuffers(ChunkDescriptor chunk, int count) {
    foreach (ref readonly var column in chunk.Archetype.Layout.BufferColumns)
      NativeMemory.Clear((byte*)chunk.Payload.Address + column.Offset, checked((nuint)count * (nuint)column.RowSize));
  }

  internal ChunkDescriptor AllocateRestoredChunk(Archetype archetype, int count) {
    ObjectDisposedException.ThrowIf(_disposed, this);
    ArgumentNullException.ThrowIfNull(archetype);
    ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);
    ArgumentOutOfRangeException.ThrowIfGreaterThan(count, archetype.Layout.Capacity);

    archetype.BindChunks(this);
    var proposedId = _freeIds.Count == 0 ? checked((uint)_chunks.Count) : _freeIds[^1];
    using var owner = PrepareChunk(archetype, proposedId);
    var chunk = owner.Chunk;
    owner.Transfer();

    if (proposedId == (uint)_chunks.Count) {
      _chunks.Add(chunk);
    }
    else {
      _freeIds.RemoveAt(_freeIds.Count - 1);
      _chunks[(int)chunk.Id] = chunk;
    }

    archetype.AddChunk(chunk);
    // The rows count from now on, and the payload has what its memory had. Buffers must be empty before anything can
    // fail, because the rows own what their headers point to.
    ClearBuffers(chunk, count);
    chunk.Count = count;
    if (count == archetype.Layout.Capacity) {
      archetype.RemoveNonFull(chunk);
    }

    Count++;
    return chunk;
  }

  internal void ReleasePayload(NativeBlock block) {
    if (block.IsDisposed) {
      return;
    }

    ActivePayloadBytes -= checked((long)block.ByteCount);
    block.Dispose();
  }

  private ChunkReservation PrepareChunk(Archetype archetype, uint proposedId) {
    var block = NativeBlock.Allocate(_allocator, ChunkLayout.PAYLOAD_BYTES, ChunkLayout.ALIGNMENT);
    var recorded = false;
    try {
      RecordPayloadAllocation(block.ByteCount);
      recorded = true;
      _faults.Before(PreparationStage.AfterNativePayload);
      return new ChunkReservation(this, archetype, proposedId, block);
    }
    catch {
      if (recorded) {
        ReleasePayload(block);
      }
      else {
        block.Dispose();
      }

      throw;
    }
  }

  private void RecordPayloadAllocation(nuint byteCount) {
    var active = checked(ActivePayloadBytes + (long)byteCount);
    var peak = Math.Max(PeakPayloadBytes, active);
    var growth = checked(GrowthEvents + 1);
    ActivePayloadBytes = active;
    PeakPayloadBytes = peak;
    GrowthEvents = growth;
  }

  private void Validate(ChunkDescriptor chunk) {
    ArgumentNullException.ThrowIfNull(chunk);
    if (!ReferenceEquals(Resolve(chunk.Id), chunk)) {
      throw new ArgumentException("Descriptor is not owned by this store.", nameof(chunk));
    }
  }
}

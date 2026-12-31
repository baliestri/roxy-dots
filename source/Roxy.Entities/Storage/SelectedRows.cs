// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using Roxy.Entities.Queries;

namespace Roxy.Entities.Storage;

/// <summary>
///   The rows a query selects, on their way to other archetypes or out of the World. They are listed first, then
///   everything they need is reserved, and then they move without anything left that can fail. A World keeps one, whose
///   lists are used again, and uses it under exclusive access.
/// </summary>
internal sealed class SelectedRows(ChunkStore store, EntityTable entities) {
  private readonly List<(QueryArchetypeBinding Binding, ChunkDescriptor Chunk, int Count)> _chunks = [];
  private readonly List<Destination> _destinations = [];
  private readonly List<ChunkRows> _reserved = [];
  private readonly List<Source> _sources = [];

  /// <summary>The archetypes that have selected rows. Each one goes where its plan says, and is freed without one.</summary>
  internal Span<Source> Sources => CollectionsMarshal.AsSpan(_sources);

  /// <summary>The rows that wait for the selected ones, in their destinations.</summary>
  internal ReadOnlySpan<ChunkRows> Reserved => CollectionsMarshal.AsSpan(_reserved);

  /// <summary>Lists what a traversal would select. What appears in the World afterwards is not part of it.</summary>
  [SuppressMessage("ReSharper", "ForCanBeConvertedToForeach",
    Justification = "Enumerating the bindings through their interface would allocate.")]
  internal void Select(QueryPlan plan, ulong since) {
    Clear();
    for (var index = 0; index < plan.Bindings.Count; index++) {
      var binding = plan.Bindings[index];
      var first = _chunks.Count;
      var rows = 0;
      foreach (var chunk in binding.Archetype.Chunks)
        if (binding.IsChanged(chunk, since) &&
            binding.CountMatches(chunk) is var count and not 0) {
          _chunks.Add((binding, chunk, count));
          rows = checked(rows + count);
        }

      if (rows != 0) {
        _sources.Add(new Source(binding.Archetype, rows, first, _chunks.Count - first));
      }
    }
  }

  /// <summary>
  ///   Reserves a row in its destination for every selected one that has a plan, and what removing all of them takes.
  ///   When it or anything after it fails, <see cref="Cancel" /> frees what it reserved.
  /// </summary>
  internal void Reserve() {
    foreach (ref var source in Sources) {
      if (source.Plan is not { } plan) {
        continue;
      }

      source.DestinationIndex = FindDestination(plan.Destination);
      ref var destination = ref CollectionsMarshal.AsSpan(_destinations)[source.DestinationIndex];
      destination.Rows = checked(destination.Rows + source.Rows);
    }

    foreach (ref var destination in CollectionsMarshal.AsSpan(_destinations)) {
      destination.Next = _reserved.Count;
      store.ReserveRows(destination.Archetype, destination.Rows, _reserved);
    }

    foreach (ref readonly var source in Sources)
      store.PrepareRemovals(source.Archetype, source.ChunkCount, _chunks.Count);
  }

  /// <summary>Frees what was reserved and not published, and forgets the rows.</summary>
  internal void Cancel() {
    store.CancelRows();
    Clear();
  }

  /// <summary>Occupies the reserved rows, which have to be written. Nothing from here on allocates or fails.</summary>
  internal void Publish()
    => store.PublishRows(_reserved);

  /// <summary>
  ///   Moves the entities that have a plan to the rows that wait for them, stamped as changed, and frees the others.
  /// </summary>
  internal void Move(ulong version) {
    foreach (var rows in _reserved) rows.Chunk.StampAll(version);
    foreach (ref readonly var source in Sources) {
      var releases = Releases(in source);
      foreach (var (binding, chunk, count) in CollectionsMarshal.AsSpan(_chunks)
                 .Slice(source.FirstChunk, source.ChunkCount)) {
        for (var first = binding.FindMatch(chunk, 0); first < chunk.Count;) {
          var end = binding.FindGap(chunk, first);
          if (source.Plan is { } plan) {
            MoveRun(plan, chunk, first, end - first,
              ref CollectionsMarshal.AsSpan(_destinations)[source.DestinationIndex]);
          }
          else {
            FreeRun(chunk, first, end - first);
          }

          if (releases) {
            ReleaseRun(source.Plan, chunk, first, end - first);
          }

          first = binding.FindMatch(chunk, end);
        }

        Remove(binding, chunk, count);
      }
    }
  }

  /// <summary>Forgets the rows, so that nothing keeps their chunks alive.</summary>
  private void Clear() {
    _chunks.Clear();
    _sources.Clear();
    _destinations.Clear();
    _reserved.Clear();
  }

  // Only entities that wait for cleanup share a destination, and a query has few archetypes.
  private int FindDestination(Archetype archetype) {
    for (var index = 0; index < _destinations.Count; index++)
      if (ReferenceEquals(_destinations[index].Archetype, archetype)) {
        return index;
      }

    _destinations.Add(new Destination { Archetype = archetype });
    return _destinations.Count - 1;
  }

  // Whether buffers of the source are left behind, or freed with their entity.
  private static bool Releases(ref readonly Source source) {
    foreach (ref readonly var column in source.Archetype.Layout.BufferColumns)
      if (source.Plan is not { } plan ||
          !plan.Destination.Contains(column.Id)) {
        return true;
      }

    return false;
  }

  private void MoveRun(TransitionPlan plan, ChunkDescriptor source, int first, int count, ref Destination destination) {
    while (count != 0) {
      var rows = _reserved[destination.Next];
      var moved = Math.Min(count, rows.Count - destination.Used);
      CopyRun(plan, source, first, rows.Chunk, rows.First + destination.Used, moved);
      first += moved;
      count -= moved;
      destination.Used += moved;
      if (destination.Used == rows.Count) {
        destination.Next++;
        destination.Used = 0;
      }
    }
  }

  private unsafe void CopyRun(TransitionPlan plan, ChunkDescriptor source, int first, ChunkDescriptor destination,
    int row, int count) {
    // A plan always changes the archetype, so the two chunks are never the same.
    foreach (var copy in plan.Copies) {
      var bytes = (long)count * copy.Size;
      Buffer.MemoryCopy((byte*)source.Payload.Address + copy.SourceOffset + (long)first * copy.Size,
        (byte*)destination.Payload.Address + copy.DestinationOffset + (long)row * copy.Size, bytes, bytes);
    }

    // The payload is not cleared between uses, so every bit of the new rows is written: kept or enabled.
    foreach (var (from, to) in plan.EnableCopies) destination.CopyEnabled(to, row, source, from, first, count);
    foreach (var column in plan.EnableDefaults) destination.SetEnabled(column, row, count, true);

    for (var index = 0; index < count; index++) {
      var entity = source.ReadEntity(first + index);
      destination.WriteEntity(row + index, entity);
      entities.Move(entity.Index, entity.Generation, new EntityLocation(destination.Id, (uint)(row + index)));
    }
  }

  private void FreeRun(ChunkDescriptor chunk, int first, int count) {
    for (var row = first; row < first + count; row++) {
      var entity = chunk.ReadEntity(row);
      entities.Destroy(entity.Index, entity.Generation);
    }
  }

  private void ReleaseRun(TransitionPlan? plan, ChunkDescriptor chunk, int first, int count) {
    for (var row = first; row < first + count; row++)
      if (plan is null) {
        store.ReleaseBuffers(chunk, row);
      }
      else {
        store.ReleaseBuffersLeftBy(chunk, row, plan.Destination);
      }
  }

  private void Remove(QueryArchetypeBinding binding, ChunkDescriptor chunk, int count) {
    if (count == chunk.Count) {
      chunk.Count = 0;
    }

    // Backwards, so that the last row, which takes the place of each one, is never a selected one that was not seen yet.
    for (var row = chunk.Count - 1; row >= 0 && count != 0; row--) {
      if (!binding.Matches(chunk, row)) {
        continue;
      }

      count--;
      var moved = chunk.RemoveAt(row);
      if (moved.WorldId != 0) {
        entities.Move(moved.Index, moved.Generation, new EntityLocation(chunk.Id, (uint)row));
      }
    }

    store.PublishRemoval(chunk);
  }

  /// <summary>The selected rows of one archetype.</summary>
  [StructLayout(LayoutKind.Auto)]
  internal struct Source(Archetype archetype, int rows, int firstChunk, int chunkCount) {
    internal Archetype Archetype { get; } = archetype;
    internal int Rows { get; } = rows;
    internal int FirstChunk { get; } = firstChunk;
    internal int ChunkCount { get; } = chunkCount;

    /// <summary>Where the rows go, or null when their entities are freed.</summary>
    internal TransitionPlan? Plan { get; set; }

    internal int DestinationIndex { get; set; }
  }

  // Next and Used are the first reserved row that has not been written yet.
  [StructLayout(LayoutKind.Auto)]
  private struct Destination {
    internal Archetype Archetype { get; init; }
    internal int Rows { get; set; }
    internal int Next { get; set; }
    internal int Used { get; set; }
  }
}

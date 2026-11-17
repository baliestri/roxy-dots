// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.Storage;

internal sealed partial class Archetype {
  private ChunkStore? _chunkOwner;

  internal List<ChunkDescriptor> Chunks { get; } = [];
  internal List<ChunkDescriptor> NonFullChunks { get; } = [];

  internal void BindChunks(ChunkStore owner) {
    if (_chunkOwner is not null &&
        !ReferenceEquals(_chunkOwner, owner)) {
      throw new ArgumentException("Archetype chunk lists belong to another store.", nameof(owner));
    }

    _chunkOwner = owner;
  }

  internal void AddChunk(ChunkDescriptor chunk) {
    chunk.ArchetypeIndex = Chunks.Count;
    Chunks.Add(chunk);
    AddNonFull(chunk);
  }

  internal void AddNonFull(ChunkDescriptor chunk) {
    if (chunk.NonFullIndex >= 0) {
      return;
    }

    chunk.NonFullIndex = NonFullChunks.Count;
    NonFullChunks.Add(chunk);
  }

  internal void RemoveNonFull(ChunkDescriptor chunk) {
    var index = chunk.NonFullIndex;
    if (index < 0) {
      return;
    }

    var last = NonFullChunks[^1];
    NonFullChunks[index] = last;
    last.NonFullIndex = index;
    NonFullChunks.RemoveAt(NonFullChunks.Count - 1);
    chunk.NonFullIndex = -1;
  }

  internal void RemoveChunk(ChunkDescriptor chunk) {
    RemoveNonFull(chunk);
    var index = chunk.ArchetypeIndex;
    var last = Chunks[^1];
    Chunks[index] = last;
    last.ArchetypeIndex = index;
    Chunks.RemoveAt(Chunks.Count - 1);
    chunk.ArchetypeIndex = -1;
  }
}

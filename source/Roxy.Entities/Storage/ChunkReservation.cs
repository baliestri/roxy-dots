// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Memory;

namespace Roxy.Entities.Storage;

// Created only for a new chunk. Copies of AppendReservation share this one authority.
internal sealed class ChunkReservation : IDisposable {
  private readonly ChunkStore _store;
  private bool _finished;

  internal ChunkReservation(ChunkStore store, Archetype archetype, uint proposedId, NativeBlock payload) {
    _store = store;
    Chunk = new ChunkDescriptor(proposedId, archetype, payload);
  }

  internal ChunkDescriptor Chunk { get; }
  internal bool IsPending => !_finished;

  public void Dispose() {
    if (_finished) {
      return;
    }

    _finished = true;
    _store.ReleasePayload(Chunk.Payload);
  }

  internal void Transfer() {
    if (_finished) {
      throw new InvalidOperationException("Chunk reservation is no longer pending.");
    }

    _finished = true;
  }
}

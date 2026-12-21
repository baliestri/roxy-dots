// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.Storage;

internal readonly struct AppendReservation : IDisposable {
  private readonly ChunkStore? _store;
  private readonly ulong _generation;

  internal AppendReservation(ChunkStore store, ulong generation, ChunkDescriptor chunk, int row) {
    _store = store;
    _generation = generation;
    Chunk = chunk;
    Row = row;
  }

  internal ChunkDescriptor Chunk { get; }
  internal int Row { get; }

  internal void Publish(Entity entity) {
    if (_store is null) {
      throw new InvalidOperationException("Append reservation is not active.");
    }

    _store.PublishAppend(_generation, Chunk, Row, entity);
  }

  public void Dispose()
    => _store?.AbortAppend(_generation);
}

// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under zlib license.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Storage;

namespace Roxy.Entities.Queries;

internal struct QueryCursor(QueryPlan plan) {
  private int _bindingIndex;
  private int _chunkIndex = -1;
  private bool _finished;
  private bool _hasCurrent;

  internal QueryArchetypeBinding CurrentBinding {
    get
    {
      EnsureCurrent();
      return plan.Bindings[_bindingIndex];
    }
  }

  internal ChunkDescriptor CurrentChunk => CurrentBinding.Archetype.Chunks[_chunkIndex];

  internal bool MoveNext() {
    _hasCurrent = false;
    if (_finished) {
      return false;
    }

    while (_bindingIndex < plan.Bindings.Count) {
      var chunks = plan.Bindings[_bindingIndex].Archetype.Chunks;
      while (++_chunkIndex < chunks.Count) {
        if (chunks[_chunkIndex].Count == 0) {
          continue;
        }

        _hasCurrent = true;
        return true;
      }

      _bindingIndex++;
      _chunkIndex = -1;
    }

    _finished = true;
    return false;
  }

  private readonly void EnsureCurrent() {
    if (!_hasCurrent) {
      throw new InvalidOperationException("Enumerator is not positioned on a chunk.");
    }
  }
}

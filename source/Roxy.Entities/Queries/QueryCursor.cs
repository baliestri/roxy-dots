// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Storage;

namespace Roxy.Entities.Queries;

/// <summary>
///   Walks the chunks of a plan. <paramref name="since" /> is the version of the previous traversal of the same
///   prepared query; it only matters to a plan with a change filter.
/// </summary>
internal struct QueryCursor(QueryPlan plan, ulong since = 0) {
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
      var binding = plan.Bindings[_bindingIndex];
      var chunks = binding.Archetype.Chunks;
      while (++_chunkIndex < chunks.Count) {
        var chunk = chunks[_chunkIndex];
        if (chunk.Count == 0 ||
            !binding.IsChanged(chunk, since) ||
            !binding.HasMatch(chunk)) {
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

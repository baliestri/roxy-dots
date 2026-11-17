// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities;

/// <summary>
///   Work done on one chunk of a write traversal that is spread over several threads by
///   <see cref="QueryWriteScope.ForEachParallel(IWriteChunkWork)" />. <see cref="Execute" /> is called for
///   different chunks at the same time: the columns of a chunk belong to the call that received it, and whatever
///   an implementation keeps outside the chunk is shared between threads and is its own to protect.
/// </summary>
public interface IWriteChunkWork {
  /// <summary>Runs on one selected chunk. The chunk must not be used after the call returns.</summary>
  void Execute(QueryWriteChunk chunk);
}

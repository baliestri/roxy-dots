// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities;

/// <summary>
///   Work done on one chunk of a read traversal that is spread over several threads by
///   <see cref="QueryReadScope.ForEachParallel(IReadChunkWork)" />. <see cref="Execute" /> is called for different
///   chunks at the same time, so whatever an implementation keeps outside the chunk is shared between threads and
///   is its own to protect.
/// </summary>
public interface IReadChunkWork {
  /// <summary>Runs on one selected chunk. The chunk must not be used after the call returns.</summary>
  void Execute(QueryReadChunk chunk);
}

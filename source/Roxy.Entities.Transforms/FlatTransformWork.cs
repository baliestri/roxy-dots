// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.Transforms;

/// <summary>
///   Computes a chunk of entities without parent and children. Asking for write access marks the chunk as changed, so it
///   waits for the first world transform that differs.
/// </summary>
internal sealed class FlatTransformWork : IWriteChunkWork {
  public void Execute(QueryWriteChunk chunk) {
    var locals = chunk.Read<LocalTransform>();
    var current = chunk.Read<WorldTransform>();
    var row = 0;
    while (row < locals.Length) {
      var matrix = locals[row].ToMatrix();
      if (!TransformMath.SameBits(in matrix, in current[row].Value)) {
        break;
      }

      row++;
    }

    if (row == locals.Length) {
      return;
    }

    var worlds = chunk.Write<WorldTransform>();
    for (; row < locals.Length; row++) worlds[row].Value = locals[row].ToMatrix();
  }
}

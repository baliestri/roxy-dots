// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities;

/// <summary>Represents parallel work executed over contiguous index ranges.</summary>
public interface IJobParallelForBatch {
  /// <summary>Executes <paramref name="count" /> iterations starting at <paramref name="startIndex" />.</summary>
  void Execute(int startIndex, int count);
}

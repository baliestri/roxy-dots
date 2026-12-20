// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities;

/// <summary>Represents parallel work executed in batches across indices <c>0..count - 1</c>.</summary>
public interface IJobParallelFor {
  /// <summary>Executes one iteration at <paramref name="index" />.</summary>
  void Execute(int index);
}

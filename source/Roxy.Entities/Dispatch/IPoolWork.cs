// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.Dispatch;

/// <summary>
///   Work a <see cref="WorkerPool" /> runs once on the calling thread and once on each worker it wakes, at the
///   same time. An implementation shares whatever the participations divide among themselves.
/// </summary>
internal interface IPoolWork {
  /// <summary>
  ///   Runs one participation. <paramref name="slot" /> tells the participations of one piece of work apart: zero
  ///   is the calling thread and the workers follow, with no number skipped, so it indexes what each of them
  ///   keeps for itself.
  /// </summary>
  void Run(int slot);
}

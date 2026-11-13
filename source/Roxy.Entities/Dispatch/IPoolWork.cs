// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under zlib license.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.Dispatch;

/// <summary>
///   Work a <see cref="WorkerPool" /> runs once on the calling thread and once on each of its workers, at the
///   same time. An implementation shares whatever the participations divide among themselves.
/// </summary>
internal interface IPoolWork {
  void Run();
}

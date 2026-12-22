// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;

namespace Roxy.Entities.Dispatch;

/// <summary>
///   The command buffers parallel runs record into before their commands reach a buffer of the World. A run rents
///   a set, with one buffer per thread that takes part, and returns it when it is done, so runs that record for
///   the World at the same time never share a buffer. Sets are kept between runs, so a warmed-up run allocates
///   nothing.
/// </summary>
internal sealed class CommandStaging(World owner) : IDisposable {
  private readonly List<StagingSet> _all = [];

  private readonly Stack<StagingSet> _free = new();

  // A plain monitor, not a Lock: the first time a Lock blocks a thread it allocates its wait event, on whichever
  // thread blocked, so contention could break the allocation contract at any moment. A monitor allocates nothing.
  [SuppressMessage("Performance", "MA0158:Use System.Threading.Lock",
    Justification = "A Lock allocates its wait event the first time it blocks a thread; a monitor never allocates.")]
  [SuppressMessage("ReSharper", "ChangeFieldTypeToSystemThreadingLock",
    Justification = "A Lock allocates its wait event the first time it blocks a thread; a monitor never allocates.")]
  private readonly object _gate = new();

  public void Dispose() {
    lock (_gate) {
      foreach (var set in _all) set.Dispose();
      _all.Clear();
      _free.Clear();
    }
  }

  /// <summary>A set with at least <paramref name="slots" /> empty buffers, for one run.</summary>
  internal StagingSet Rent(int slots) {
    StagingSet set;
    lock (_gate) {
      if (!_free.TryPop(out set!)) {
        set = new StagingSet(owner);
        _all.Add(set);
      }
    }

    // Only the thread that rented the set touches it until every thread of the run is given its buffer.
    set.Ensure(slots);
    return set;
  }

  /// <summary>
  ///   Gives a set back empty. Starting its buffers over is what makes every deferred entity they issued during
  ///   the run invalid from here on.
  /// </summary>
  internal void Return(StagingSet set) {
    set.Reset();
    lock (_gate) {
      _free.Push(set);
    }
  }
}

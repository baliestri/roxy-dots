// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.Diagnostics;

internal sealed class PreparationFaults {
  private bool _persistent;
  private int _remainingOccurrences;
  private PreparationStage _stage;

  /// <summary>
  ///   Makes one occurrence of a stage fail, or that one and all that follow when <paramref name="persistent" /> is
  ///   true.
  /// </summary>
  internal void Arm(PreparationStage stage, int occurrence = 1, bool persistent = false) {
    ArgumentOutOfRangeException.ThrowIfNegativeOrZero(occurrence);
    _stage = stage;
    _remainingOccurrences = occurrence;
    _persistent = persistent;
  }

  internal void Disarm()
    => _remainingOccurrences = 0;

  internal void Before(PreparationStage stage) {
    if (_remainingOccurrences == 0 ||
        _stage != stage) {
      return;
    }

    if (--_remainingOccurrences == 0) {
      _remainingOccurrences = _persistent ? 1 : 0;
#pragma warning disable MA0012 // This internal failpoint deterministically simulates an allocation failure.
      throw new OutOfMemoryException("Preparation allocation failed.");
#pragma warning restore MA0012
    }
  }
}

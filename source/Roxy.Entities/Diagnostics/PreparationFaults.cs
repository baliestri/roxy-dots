// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.Diagnostics;

internal sealed class PreparationFaults {
  private int _remainingOccurrences;
  private PreparationStage _stage;

  internal void Arm(PreparationStage stage, int occurrence = 1) {
    ArgumentOutOfRangeException.ThrowIfNegativeOrZero(occurrence);
    _stage = stage;
    _remainingOccurrences = occurrence;
  }

  internal void Disarm()
    => _remainingOccurrences = 0;

  internal void Before(PreparationStage stage) {
    if (_remainingOccurrences == 0 ||
        _stage != stage) {
      return;
    }

    _remainingOccurrences--;
    if (_remainingOccurrences == 0) {
#pragma warning disable MA0012 // This internal failpoint deterministically simulates an allocation failure.
      throw new OutOfMemoryException("Preparation allocation failed.");
#pragma warning restore MA0012
    }
  }
}

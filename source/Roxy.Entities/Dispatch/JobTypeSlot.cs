// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.Dispatch;

internal static class JobTypeSlot {
  private static int _nextIndex;

  internal static int Allocate()
    => Interlocked.Increment(ref _nextIndex) - 1;
}

internal static class JobTypeSlot<TJob> where TJob : struct {
  internal readonly static int Index = JobTypeSlot.Allocate();
}

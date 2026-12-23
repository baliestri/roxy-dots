// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.InteropServices;

namespace Roxy.Entities;

/// <summary>
///   The outcome of one playback. Indices are zero-based; a successful playback reports FailedCommandIndex -1 and
///   AppliedCount equal to the recorded count. On failure the applied prefix stays applied and the suffix never runs.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct PlaybackResult(int AppliedCount, int FailedCommandIndex, PlaybackError Error) {
  /// <summary>Whether every recorded command was applied.</summary>
  public bool Succeeded => Error == PlaybackError.None;

  /// <summary>The group of <see cref="Error" />, which suggests how to react to it.</summary>
  public PlaybackErrorCategory Category
    => Error switch {
      PlaybackError.None => PlaybackErrorCategory.None,
      PlaybackError.ResourceExhausted => PlaybackErrorCategory.Resources,
      PlaybackError.Unexpected => PlaybackErrorCategory.Unexpected,
      var _ => PlaybackErrorCategory.Semantic
    };
}

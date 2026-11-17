// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities;

/// <summary>
///   Thrown by a <see cref="Schedule" /> when the commands of a group fail at playback. The applied prefix stays
///   applied and the groups after it do not run.
/// </summary>
public sealed class SchedulePlaybackException : InvalidOperationException {
  internal SchedulePlaybackException(string group, PlaybackResult result)
    : base(FormattableString.Invariant(
      $"Playback of the commands of group '{group}' failed with {result.Error} at command {result.FailedCommandIndex}, after applying {result.AppliedCount}.")) {
    Group = group;
    Result = result;
  }

  /// <summary>The group whose commands failed.</summary>
  public string Group { get; }

  /// <summary>The result of the failed playback.</summary>
  public PlaybackResult Result { get; }
}

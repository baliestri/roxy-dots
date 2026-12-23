// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities;

/// <summary>The lifecycle stage of a <see cref="CommandBuffer" />.</summary>
public enum CommandBufferState {
  /// <summary>Commands can be recorded, and the buffer can be played back.</summary>
  Recording,

  /// <summary>A playback is running; the buffer accepts no other operation.</summary>
  Playing,

  /// <summary>The last playback applied every command. Reset the buffer to record again.</summary>
  Completed,

  /// <summary>The last playback stopped at a command that failed. Reset the buffer to record again.</summary>
  Faulted,

  /// <summary>The storage was released and the buffer cannot be used again.</summary>
  Disposed
}

// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities;

/// <summary>Describes why a recorded command could not be applied.</summary>
public enum PlaybackError {
  /// <summary>Every command was applied.</summary>
  None,

  /// <summary>The target is not a valid handle, such as the default value.</summary>
  InvalidEntity,

  /// <summary>
  ///   The target was destroyed before the command ran. While it awaits cleanup, only commands on the cleanup components
  ///   it still has do not fail with this.
  /// </summary>
  EntityNotAlive,

  /// <summary>The entity already has the component that the command adds.</summary>
  ComponentAlreadyPresent,

  /// <summary>The entity lacks the component that the command needs.</summary>
  ComponentAbsent,

  /// <summary>Memory ran out while the command was applied.</summary>
  ResourceExhausted,

  /// <summary>The command threw an exception, which playback rethrows.</summary>
  Unexpected
}

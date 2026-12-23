// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities;

/// <summary>Groups playback errors by how a caller can react to them.</summary>
public enum PlaybackErrorCategory {
  /// <summary>Nothing failed.</summary>
  None,

  /// <summary>A command does not fit the state of the World, such as removing a component the entity lacks.</summary>
  Semantic,

  /// <summary>Memory ran out while a command was applied.</summary>
  Resources,

  /// <summary>An exception that playback does not expect was thrown.</summary>
  Unexpected
}

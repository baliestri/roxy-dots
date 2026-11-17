// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities;

/// <summary>Groups playback errors by how a caller can react to them.</summary>
public enum PlaybackErrorCategory {
  None,
  Semantic,
  Resources,
  Unexpected
}

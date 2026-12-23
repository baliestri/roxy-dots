// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Stride.Graphics;

namespace Roxy.Entities.Stride;

/// <summary>A crowd that may have data to send before the scene is drawn.</summary>
internal interface ICrowdUpload {
  /// <summary>Sends what the last sync packed, once.</summary>
  void Upload(CommandList commandList);
}

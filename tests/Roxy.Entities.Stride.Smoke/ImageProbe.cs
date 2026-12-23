// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Stride.Core;
using Stride.Core.Mathematics;
using Stride.Rendering;
using Stride.Rendering.Compositing;

namespace Roxy.Entities.Stride.Smoke;

/// <summary>
///   Reads back, on request, what the compositor has drawn when it reaches this point. After a frame is presented,
///   the back buffer can already be an older image.
/// </summary>
public sealed class ImageProbe : SceneRendererBase {
  private bool _isRequested;

  [DataMemberIgnore]
  public Color[]? Image { get; private set; }

  public void Request() {
    Image = null;
    _isRequested = true;
  }

  protected override void DrawCore(RenderContext context, RenderDrawContext drawContext) {
    if (!_isRequested) {
      return;
    }

    _isRequested = false;
    Image = drawContext.CommandList.RenderTarget.GetData<Color>(drawContext.CommandList);
  }
}

// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Stride.Core;
using Stride.Rendering;
using Stride.Rendering.Compositing;

namespace Roxy.Entities.Stride.Smoke;

/// <summary>Records what the drawing thread has allocated when the compositor reaches this point.</summary>
public sealed class AllocationProbe : SceneRendererBase {
  [DataMemberIgnore]
  public long AllocatedBytes { get; private set; }

  protected override void DrawCore(RenderContext context, RenderDrawContext drawContext)
    => AllocatedBytes = GC.GetAllocatedBytesForCurrentThread();
}

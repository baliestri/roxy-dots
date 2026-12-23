// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Stride.Core;
using Stride.Rendering;
using Stride.Rendering.Compositing;

namespace Roxy.Entities.Stride;

/// <summary>Uploads every crowd of one compositor before the scene is drawn.</summary>
internal sealed class CrowdUploadRenderer : SceneRendererBase {
  /// <summary>Not data of the compositor: Stride would try to serialize the crowds.</summary>
  [DataMemberIgnore]
  internal List<ICrowdUpload> Crowds { get; } = [];

  /// <summary>
  ///   Finds the renderer of <paramref name="compositor" />, or adds it together with the render feature that draws
  ///   instances. Nothing changes when the compositor cannot draw a crowd.
  /// </summary>
  /// <exception cref="InvalidOperationException">The compositor draws no scene, or no meshes.</exception>
  internal static CrowdUploadRenderer GetOrAdd(GraphicsCompositor? compositor) {
    if (compositor?.Game is not { } scene) {
      throw new InvalidOperationException(
        "The game has no graphics compositor that draws a scene. Create the crowd after setting it.");
    }

    var meshes = compositor.RenderFeatures.OfType<MeshRenderFeature>().FirstOrDefault()
                 ?? throw new InvalidOperationException("The graphics compositor has no MeshRenderFeature.");
    if (!meshes.RenderFeatures.OfType<InstancingRenderFeature>().Any()) {
      meshes.RenderFeatures.Add(new InstancingRenderFeature());
    }

    if (scene is SceneRendererCollection renderers) {
      if (renderers.Children.OfType<CrowdUploadRenderer>().FirstOrDefault() is { } existing) {
        return existing;
      }
    }
    else {
      renderers = new SceneRendererCollection();
      renderers.Children.Add(scene);
      compositor.Game = renderers;
    }

    var added = new CrowdUploadRenderer();
    renderers.Children.Insert(0, added);
    return added;
  }

  /// <inheritdoc />
  protected override void DrawCore(RenderContext context, RenderDrawContext drawContext) {
    foreach (var crowd in Crowds) crowd.Upload(drawContext.CommandList);
  }
}

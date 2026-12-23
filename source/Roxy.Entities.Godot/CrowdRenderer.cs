// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using Godot;

namespace Roxy.Entities.Godot;

/// <summary>
///   Draws every entity that has <typeparamref name="TTag" /> and <see cref="InstanceTransform" /> through one
///   <see cref="MultiMesh" />. One tag stands for one crowd: one mesh and one material set. The renderer controls
///   the instance counts and the buffer of the <see cref="MultiMesh" />, but owns neither it nor the World, and
///   must be disposed before the World. Use it on the main thread.
/// </summary>
public sealed class CrowdRenderer<TTag> : IDisposable where TTag : unmanaged, IComponent {
  private readonly MultiMesh _multiMesh;
  private readonly InstancePacker<TTag> _packer;
  private bool _isDisposed;

  /// <summary>Prepares the crowd and allocates <paramref name="initialCapacity" /> instances.</summary>
  /// <exception cref="ArgumentException">
  ///   <paramref name="multiMesh" /> is not 3D, or uses colors or custom data.
  /// </exception>
  public CrowdRenderer(World world, MultiMesh multiMesh, int initialCapacity = 1024) {
    ArgumentNullException.ThrowIfNull(world);
    ArgumentNullException.ThrowIfNull(multiMesh);
    if (multiMesh.TransformFormat != MultiMesh.TransformFormatEnum.Transform3D ||
        multiMesh.UseColors ||
        multiMesh.UseCustomData) {
      throw new ArgumentException("The MultiMesh must use 3D transforms, without colors or custom data.",
        nameof(multiMesh));
    }

    _multiMesh = multiMesh;
    _packer = new InstancePacker<TTag>(world, initialCapacity);
    _multiMesh.InstanceCount = _packer.Capacity;
    _multiMesh.VisibleInstanceCount = 0;
  }

  /// <summary>How many instances the last <see cref="Sync" /> made visible.</summary>
  [SuppressMessage("ReSharper", "UnusedAutoPropertyAccessor.Global",
    Justification = "Public API for applications; the headless smoke that uses it is outside the solution.")]
  public int VisibleCount { get; private set; }

  /// <summary>How many instances fit before the buffers grow. It doubles when needed and never shrinks.</summary>
  [SuppressMessage("ReSharper", "UnusedMember.Global",
    Justification = "Public API for applications; the headless smoke that uses it is outside the solution.")]
  public int Capacity => _packer.Capacity;

  /// <summary>Hides the crowd and releases the transform buffer. Disposing it again does nothing.</summary>
  public void Dispose() {
    if (_isDisposed) {
      return;
    }

    _isDisposed = true;
    VisibleCount = 0;
    _packer.Dispose();
    if (GodotObject.IsInstanceValid(_multiMesh)) {
      _multiMesh.VisibleInstanceCount = 0;
    }
  }

  /// <summary>
  ///   Copies the transforms of the crowd and uploads them. Call it once per frame, after the systems that write
  ///   them. If reading the World fails, nothing is uploaded and the previous frame remains.
  /// </summary>
  [SuppressMessage("ReSharper", "UnusedMember.Global",
    Justification = "Public API for applications; the headless smoke that uses it is outside the solution.")]
  public void Sync() {
    ObjectDisposedException.ThrowIf(_isDisposed, this);
    var visible = _packer.Pack();
    if (_multiMesh.InstanceCount != _packer.Capacity) {
      _multiMesh.InstanceCount = _packer.Capacity;
    }

    RenderingServer.MultimeshSetBuffer(_multiMesh.GetRid(), _packer.Buffer);
    _multiMesh.VisibleInstanceCount = visible;
    VisibleCount = visible;
  }
}

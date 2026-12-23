// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Stride.Engine;
using Stride.Graphics;

namespace Roxy.Entities.Stride;

/// <summary>
///   Draws every entity that has <typeparamref name="TTag" /> and <see cref="InstanceTransform" /> through one
///   <see cref="ModelComponent" />. One tag stands for one crowd: one model and its materials. The renderer controls
///   whether the model is enabled, but owns neither it nor the World, and must be disposed before the World. Use it on
///   the main thread.
/// </summary>
public sealed class CrowdRenderer<TTag> : IDisposable, ICrowdUpload where TTag : unmanaged, IComponent {
  private readonly CrowdBuffers _buffers;
  private readonly InstancingUserBuffer _instances;
  private readonly InstancingComponent _instancing;
  private readonly ModelComponent _model;
  private readonly InstancePacker<TTag> _packer;
  private readonly CrowdUploadRenderer _uploads;
  private bool _isDisposed;
  private bool _isUploadPending;

  /// <summary>
  ///   Prepares the crowd and allocates <paramref name="initialCapacity" /> instances. The entity of
  ///   <paramref name="model" /> receives an <see cref="InstancingComponent" />, and its own transform has no effect.
  /// </summary>
  /// <exception cref="ArgumentException">
  ///   <paramref name="model" /> belongs to no entity, or its entity is already instanced.
  /// </exception>
  /// <exception cref="InvalidOperationException">The graphics compositor of the game cannot draw a crowd.</exception>
  public CrowdRenderer(World world, Game game, ModelComponent model, int initialCapacity = 1024) {
    ArgumentNullException.ThrowIfNull(world);
    ArgumentNullException.ThrowIfNull(game);
    ArgumentNullException.ThrowIfNull(model);
    if (model.Entity is not { } entity) {
      throw new ArgumentException("The model must belong to an entity.", nameof(model));
    }

    if (entity.Get<InstancingComponent>() is not null) {
      throw new ArgumentException("The entity of the model already has an InstancingComponent.", nameof(model));
    }

    _model = model;
    _packer = new InstancePacker<TTag>(world, initialCapacity);
    try {
      _buffers = new CrowdBuffers(game.GraphicsDevice, initialCapacity);
      _uploads = CrowdUploadRenderer.GetOrAdd(game.SceneSystem.GraphicsCompositor);
    }
    catch {
      _buffers?.Dispose();
      _packer.Dispose();
      throw;
    }

    _instances = new InstancingUserBuffer { ModelTransformUsage = ModelTransformUsage.Ignore };
    _instancing = new InstancingComponent { Type = _instances };
    Show();
    entity.Add(_instancing);
    _uploads.Crowds.Add(this);
  }

  /// <summary>How many instances fit before the buffers grow. It doubles when needed and never shrinks.</summary>
  public int Capacity => _packer.Capacity;

  /// <summary>How many instances the last <see cref="Sync" /> made visible.</summary>
  public int VisibleCount { get; private set; }

  void ICrowdUpload.Upload(CommandList commandList) {
    if (!_isUploadPending) {
      return;
    }

    _isUploadPending = false;
    _buffers.Upload(commandList, _packer.Worlds, _packer.Inverses);
  }

  /// <summary>Hides the crowd and releases its buffers. Disposing it again does nothing.</summary>
  public void Dispose() {
    if (_isDisposed) {
      return;
    }

    _isDisposed = true;
    _isUploadPending = false;
    VisibleCount = 0;
    _model.Enabled = false;
    _instancing.Entity?.Remove(_instancing);
    _uploads.Crowds.Remove(this);
    _buffers.Dispose();
    _packer.Dispose();
  }

  /// <summary>
  ///   Copies the transforms of the crowd, which are uploaded before the scene is drawn. Call it once per frame, after
  ///   the systems that write them. If reading the World fails, nothing is uploaded and the previous frame remains.
  /// </summary>
  public void Sync() {
    ObjectDisposedException.ThrowIf(_isDisposed, this);
    _packer.Pack();
    _isUploadPending = false;
    _buffers.Resize(_packer.Capacity);
    _isUploadPending = _packer.Count > 0;
    VisibleCount = _packer.Count;
    Show();
  }

  private void Show() {
    _instances.InstanceWorldBuffer = _buffers.Worlds;
    _instances.InstanceWorldInverseBuffer = _buffers.Inverses;
    _instances.InstanceCount = _packer.Count;
    _instances.BoundingBox = _packer.Bounds;
    // With no instances, Stride draws the model once as an ordinary one.
    _model.Enabled = _packer.Count > 0;
  }
}

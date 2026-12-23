// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Stride.Core.Mathematics;
using Stride.Graphics;
using Buffer = Stride.Graphics.Buffer;

namespace Roxy.Entities.Stride;

/// <summary>
///   The two GPU buffers of one crowd. Replaced buffers were bound by the previous frame, so they are kept until the
///   next call to <see cref="Resize" />.
/// </summary>
internal sealed class CrowdBuffers : IDisposable {
  private readonly GraphicsDevice _device;
  private Pair _current;
  private Pair? _retired;

  internal CrowdBuffers(GraphicsDevice device, int capacity) {
    _device = device;
    _current = Create(capacity);
  }

  private int Capacity => _current.Worlds.ElementCount;

  internal Buffer Inverses => _current.Inverses;

  internal Buffer Worlds => _current.Worlds;

  public void Dispose() {
    _retired?.Dispose();
    _retired = null;
    _current.Dispose();
  }

  /// <summary>Releases the buffers that an earlier call replaced, and replaces the current ones if needed.</summary>
  internal void Resize(int capacity) {
    _retired?.Dispose();
    _retired = null;
    if (capacity == Capacity) {
      return;
    }

    var next = Create(capacity);
    _retired = _current;
    _current = next;
  }

  internal void Upload(CommandList commandList, ReadOnlySpan<Matrix> worlds, ReadOnlySpan<Matrix> inverses) {
    _current.Worlds.SetData(commandList, worlds);
    _current.Inverses.SetData(commandList, inverses);
  }

  private Pair Create(int capacity) {
    var worlds = CreateBuffer(capacity);
    try {
      return new Pair(worlds, CreateBuffer(capacity));
    }
    catch {
      worlds.Dispose();
      throw;
    }
  }

  private Buffer CreateBuffer(int capacity)
    => Buffer.New<Matrix>(_device, capacity, BufferFlags.ShaderResource | BufferFlags.StructuredBuffer,
      GraphicsResourceUsage.Dynamic);

  private sealed record Pair(Buffer Worlds, Buffer Inverses) : IDisposable {
    public void Dispose() {
      Worlds.Dispose();
      Inverses.Dispose();
    }
  }
}

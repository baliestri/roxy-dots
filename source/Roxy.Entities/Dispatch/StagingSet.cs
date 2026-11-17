// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.Dispatch;

/// <summary>One staging buffer per thread of a run, indexed by the slot the pool gives each thread.</summary>
internal sealed class StagingSet(World owner) : IDisposable {
  private CommandBuffer[] _buffers = [];

  /// <summary>The buffer of one slot. Only the thread that was given the slot records into it.</summary>
  internal CommandBuffer this[int slot] => _buffers[slot];

  public void Dispose() {
    foreach (var buffer in _buffers) buffer.Dispose();
    _buffers = [];
  }

  internal void Ensure(int slots) {
    if (slots <= _buffers.Length) {
      return;
    }

    var buffers = new CommandBuffer[slots];
    _buffers.CopyTo(buffers, 0);
    for (var slot = _buffers.Length; slot < slots; slot++) buffers[slot] = owner.CreateStagingBuffer();
    _buffers = buffers;
  }

  internal void Reset() {
    foreach (var buffer in _buffers) buffer.Reset();
  }
}

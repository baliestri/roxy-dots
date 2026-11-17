// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.Dispatch;

/// <summary>
///   The command buffers the threads of a parallel run record into, one per slot, for the World whose buffer the
///   run was given. They are kept between runs, so a warmed-up run allocates nothing, and one run uses them at a
///   time.
/// </summary>
internal sealed class CommandStaging(World owner) : IDisposable {
  private CommandBuffer[] _buffers = [];
  private bool _held;

  /// <summary>The buffer of one slot. Only the thread that was given the slot records into it.</summary>
  internal CommandBuffer this[int slot] => _buffers[slot];

  public void Dispose() {
    foreach (var buffer in _buffers) buffer.Dispose();
    _buffers = [];
  }

  /// <summary>
  ///   Takes the buffers for one run and makes sure there is one for each of <paramref name="slots" />. Called by
  ///   the thread that starts the run, before any other thread sees them.
  /// </summary>
  internal void Hold(int slots) {
    if (_held) {
      throw new InvalidOperationException(
        "A parallel run is already recording commands for this World; one cannot be started from inside another.");
    }

    if (slots > _buffers.Length) {
      var buffers = new CommandBuffer[slots];
      _buffers.CopyTo(buffers, 0);
      for (var slot = _buffers.Length; slot < slots; slot++) buffers[slot] = owner.CreateStagingBuffer();
      _buffers = buffers;
    }

    _held = true;
  }

  /// <summary>
  ///   Gives the buffers back empty. Starting them over is what makes every deferred entity they issued during
  ///   the run invalid from here on.
  /// </summary>
  internal void Release() {
    foreach (var buffer in _buffers) buffer.Reset();
    _held = false;
  }
}

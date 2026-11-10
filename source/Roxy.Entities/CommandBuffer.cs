// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under zlib license.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Commands;

namespace Roxy.Entities;

/// <summary>
///   Records structural commands bound to one World into owned, reusable storage. A single producer is supported;
///   state guards detect misuse, they do not synchronize threads.
/// </summary>
public sealed partial class CommandBuffer : IDisposable {
  private readonly World _owner;

  internal CommandBuffer(World owner, CommandStorage storage) {
    _owner = owner;
    Storage = storage;
  }

  public CommandBufferState State { get; private set; }

  internal CommandStorage Storage { get; }

  /// <summary>Releases the storage arrays. Idempotent outside Playing and valid after the World was disposed.</summary>
  public void Dispose() {
    if (State == CommandBufferState.Disposed) {
      return;
    }

    RequireNotPlaying(State);
    Storage.Dispose();
    State = CommandBufferState.Disposed;
  }

  /// <summary>Reserves absolute capacities; existing capacity is never reduced.</summary>
  public void EnsureCapacity(int commandCapacity, int payloadByteCapacity) {
    RequireRecording(State);
    Storage.EnsureCapacity(commandCapacity, payloadByteCapacity);
  }

  /// <summary>Clears the logical lengths, keeps capacity and returns to Recording. No live World is required.</summary>
  public void Reset() {
    ObjectDisposedException.ThrowIf(State == CommandBufferState.Disposed, this);
    RequireNotPlaying(State);
    Storage.Reset();
    State = CommandBufferState.Recording;
  }

  public CommandBufferStatistics GetStatistics() {
    ObjectDisposedException.ThrowIf(State == CommandBufferState.Disposed, this);
    // Nothing is applied until playback exists; TotalApplied becomes a cumulative counter with it.
    return new CommandBufferStatistics(Storage.Count, Storage.CommandCapacity, Storage.PayloadBytes,
      Storage.PayloadCapacity, Storage.GrowthEvents, Storage.TotalRecorded, 0);
  }

  internal static void RequireRecording(CommandBufferState state) {
    ObjectDisposedException.ThrowIf(state == CommandBufferState.Disposed, typeof(CommandBuffer));
    if (state != CommandBufferState.Recording) {
      throw new InvalidOperationException("The command buffer is not recording; call Reset first.");
    }
  }

  internal static void RequireNotPlaying(CommandBufferState state) {
    if (state == CommandBufferState.Playing) {
      throw new InvalidOperationException("The command buffer is playing back.");
    }
  }
}

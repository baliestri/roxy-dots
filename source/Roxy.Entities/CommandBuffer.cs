// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using Roxy.Entities.Commands;

namespace Roxy.Entities;

/// <summary>
///   Records structural commands bound to one World into owned, reusable storage. A single producer is supported;
///   state guards detect misuse, they do not synchronize threads.
/// </summary>
public sealed partial class CommandBuffer : IDisposable {
  internal CommandBuffer(World owner, CommandStorage storage, bool staging = false) {
    Owner = owner;
    _staging = staging;
    Storage = storage;
    ReserveCreated(0);
  }

  /// <summary>
  ///   The current lifecycle stage. Commands can be recorded only while it is
  ///   <see cref="CommandBufferState.Recording" />.
  /// </summary>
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
    ReserveCreated(0);
  }

  /// <summary>
  ///   Clears the logical lengths and LastResult, keeps capacity and returns to Recording. No live World is required.
  /// </summary>
  public void Reset() {
    ObjectDisposedException.ThrowIf(State == CommandBufferState.Disposed, this);
    RequireNotPlaying(State);
    Storage.Reset();
    ResetCreated();
    _segmentCreated = 0;
    LastResult = null;
    State = CommandBufferState.Recording;
  }

  /// <summary>Returns the current counters of this buffer. Fails after the buffer was disposed.</summary>
  public CommandBufferStatistics GetStatistics() {
    ObjectDisposedException.ThrowIf(State == CommandBufferState.Disposed, this);
    return new CommandBufferStatistics(Storage.Count, Storage.CommandCapacity, Storage.PayloadBytes,
      Storage.PayloadCapacity, Storage.GrowthEvents, Storage.TotalRecorded, _totalApplied);
  }

  internal static void RequireRecording(CommandBufferState state) {
    if (state == CommandBufferState.Disposed) {
      ThrowDisposed();
    }

    if (state != CommandBufferState.Recording) {
      throw new InvalidOperationException("The command buffer is not recording; call Reset first.");
    }
  }

  internal static void RequireNotPlaying(CommandBufferState state) {
    if (state == CommandBufferState.Playing) {
      throw new InvalidOperationException("The command buffer is playing back.");
    }
  }

  // Not ObjectDisposedException.ThrowIf with a Type: on .NET 10 the JIT inlines it down to the reflection cache of
  // the runtime, and compiling the caller then allocates the statics of that cache on the calling thread.
  [DoesNotReturn]
  [MethodImpl(MethodImplOptions.NoInlining)]
  private static void ThrowDisposed()
    => throw new ObjectDisposedException(typeof(CommandBuffer).FullName);
}

// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Commands;

namespace Roxy.Entities;

public sealed partial class CommandBuffer {
  private long _totalApplied;

  /// <summary>The result of the last playback; cleared by Reset and still readable after Dispose.</summary>
  public PlaybackResult? LastResult { get; private set; }

  /// <summary>
  ///   Applies the recorded commands in order under exclusive structural access. Misuse throws before Playing and
  ///   leaves the buffer recordable. A semantic or resource failure stops at the failing command, keeps the applied
  ///   prefix and faults the buffer until Reset; an unexpected failure is recorded and rethrown. A creation and the
  ///   components recorded right after it are applied in one step, and still count as one command each.
  /// </summary>
  public PlaybackResult Playback() {
    RequireRecording(State);
    var token = Owner.AcquireStructural();
    var index = 0;
    var applied = 0;
    try {
      State = CommandBufferState.Playing;
      while (index < Storage.Count) {
        var record = Storage.GetRecord(index);
        var count = record.Kind == CommandKind.Create ? ApplyCreateWithComponents(token, index, in record) : 0;
        if (count != 0) {
          index += count;
          applied += count;
          CountApplied(count);
          continue;
        }

        PlaybackError error;
        try {
          if (record.Kind == CommandKind.Create) {
            error = ApplyCreate(token, in record);
          }
          else {
            var resolved = ResolveTarget(in record);
            error = Owner.ApplyRecorded(token, in resolved, Storage.GetPayload(in resolved));
          }
        }
        catch (OutOfMemoryException) {
          error = PlaybackError.ResourceExhausted;
        }

        if (error != PlaybackError.None) {
          return Finish(new PlaybackResult(applied, index, error), CommandBufferState.Faulted);
        }

        index++;
        applied++;
        CountApplied(1);
      }

      return Finish(new PlaybackResult(applied, -1, PlaybackError.None), CommandBufferState.Completed);
    }
    catch {
      Finish(new PlaybackResult(applied, index, PlaybackError.Unexpected), CommandBufferState.Faulted);
      throw;
    }
    finally {
      Owner.Release(token);
    }
  }

  private void CountApplied(int count) {
    _totalApplied = long.MaxValue - _totalApplied < count ? long.MaxValue : _totalApplied + count;
    Owner.OnCommandsExecuted(count);
  }

  private PlaybackResult Finish(PlaybackResult result, CommandBufferState state) {
    // The result is published before leaving Playing.
    LastResult = result;
    State = state;
    return result;
  }
}

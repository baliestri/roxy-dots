// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Access;
using Roxy.Entities.Commands;

namespace Roxy.Entities;

public sealed partial class CommandBuffer {
  // One position per recorded creation, filled by playback. It outlives Dispose so a created entity can still be
  // resolved, like LastResult.
  private Entity[] _created = [];
  private int _deferredCount;
  private int _epoch;

  /// <summary>
  ///   Records the creation of an empty entity. The result targets later commands of this recording and resolves
  ///   to the created entity after playback.
  /// </summary>
  public DeferredEntity Create() {
    RequireRecording(State);
    Owner.EnsureCommandRecording();
    // Reserved before the record exists, so a failure here records nothing.
    ReserveCreated(_deferredCount + 1);
    Append(new CommandRecord(CommandKind.Create, default, default, 0, 0) { Deferred = _deferredCount + 1 }, []);
    return new DeferredEntity(this, _deferredCount++, _epoch);
  }

  /// <summary>
  ///   Returns the entity a recorded creation produced. Fails before playback, for a creation that playback did
  ///   not reach, and for a value that does not belong to the current recording of this buffer.
  /// </summary>
  public Entity Resolve(DeferredEntity deferred) {
    if (TryResolve(deferred, out var entity)) {
      return entity;
    }

    if (deferred.Owner is { _staging: true }) {
      throw new InvalidOperationException(PARALLEL_DEFERRED);
    }

    if (!BelongsToRecording(deferred)) {
      throw new InvalidOperationException(
        "The deferred entity does not belong to the current recording of this command buffer.");
    }

    throw new InvalidOperationException(State == CommandBufferState.Recording
      ? "The deferred entity has not been created yet; play the command buffer back first."
      : "The creation of the deferred entity was not applied by playback.");
  }

  /// <summary>Like <see cref="Resolve" />, returning false instead of failing.</summary>
  public bool TryResolve(DeferredEntity deferred, out Entity entity) {
    // A staging buffer is never played back, so nothing it issued is ever created under that name.
    entity = !_staging && BelongsToRecording(deferred) ? _created[deferred.Index] : default;
    return entity != default;
  }

  private bool BelongsToRecording(DeferredEntity deferred)
    => ReferenceEquals(deferred.Owner, this) && deferred.Epoch == _epoch &&
       (uint)deferred.Index < (uint)_deferredCount;

  // Applies a creation and the components recorded right after it in one step, and returns how many commands that
  // was. Zero means that nothing was applied, and the creation is applied on its own.
  private int ApplyCreateWithComponents(AccessToken token, int index, in CommandRecord record) {
    if (!IsCreation(in record)) {
      return 0;
    }

    var count = Owner.CreateRecorded(token, Storage, index, out var entity);
    if (count != 0) {
      _created[record.Deferred - 1] = entity;
    }

    return count;
  }

  private bool IsCreation(in CommandRecord record)
    => record.Deferred > 0 && record.Deferred <= _deferredCount && record.PayloadLength == 0;

  private PlaybackError ApplyCreate(AccessToken token, in CommandRecord record) {
    if (!IsCreation(in record)) {
      throw new ArgumentException("Create records carry a deferred position and no payload.", nameof(record));
    }

    _created[record.Deferred - 1] = Owner.CreateUnderAccess(token);
    return PlaybackError.None;
  }

  // A record that targets a deferred entity is applied to the entity its creation produced earlier in this
  // playback. Creations always precede their uses, so a missing entity here is a defect, not a playback error.
  private CommandRecord ResolveTarget(in CommandRecord record) {
    if (record.Deferred == 0) {
      return record;
    }

    if (record.Deferred < 0 ||
        record.Deferred > _deferredCount ||
        _created[record.Deferred - 1] == default) {
      throw new InvalidOperationException("A recorded command targets a deferred entity that was not created.");
    }

    return record with { Entity = _created[record.Deferred - 1], Deferred = 0 };
  }

  // Sized with the command capacity, so recording into reserved capacity allocates nothing.
  private void ReserveCreated(int required) {
    var capacity = Math.Max(required, Storage.CommandCapacity);
    if (capacity > _created.Length) {
      Array.Resize(ref _created, capacity);
    }
  }

  private void ResetCreated() {
    Array.Clear(_created, 0, _deferredCount);
    _deferredCount = 0;
    _epoch = unchecked(_epoch + 1);
    _gaveReference = false;
  }
}

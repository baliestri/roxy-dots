// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Access;
using Roxy.Entities.Commands;

namespace Roxy.Entities;

public sealed partial class CommandBuffer {
  /// <summary>
  ///   Records a <see cref="World.Clone" />. The source is read at playback, so the copy has what the commands recorded
  ///   before this one did to it. The result targets later commands of this recording and resolves to the copy after
  ///   playback, like the one of <see cref="Create" />. Playback fails with <see cref="PlaybackError.EntityNotAlive" />
  ///   when the source is not alive.
  /// </summary>
  public DeferredEntity Clone(Entity source)
    => RecordClone(Target(source).Entity, false);

  /// <inheritdoc cref="Clone(Entity)" />
  public DeferredEntity Clone(DeferredEntity source) {
    var position = Target(source).Deferred - 1;
    // The handle that Reference gives. As a reference, it is renumbered when the record is appended to another buffer.
    return RecordClone(new Entity(_referenceWorld, (uint)position, ReferenceGeneration), true);
  }

  private DeferredEntity RecordClone(Entity source, bool isReference) {
    // Reserved before the record exists, so a failure here records nothing.
    ReserveCreated(_deferredCount + 1);
    Append(new CommandRecord(CommandKind.Clone, source, default, 0, 0) {
      Deferred = _deferredCount + 1, HoldsReferences = isReference
    }, []);
    return new DeferredEntity(this, _deferredCount++, _epoch);
  }

  private PlaybackError ApplyClone(AccessToken token, in CommandRecord record) {
    if (!IsCreation(in record)) {
      throw new ArgumentException("Clone records carry a deferred position and no payload.", nameof(record));
    }

    var source = record.HoldsReferences ? ResolveReference(record.Entity, record.ReferenceShift) : record.Entity;
    var error = Owner.CloneRecorded(token, source, out var copy);
    _created[record.Deferred - 1] = copy;
    return error;
  }
}

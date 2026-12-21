// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Commands;

namespace Roxy.Entities;

public sealed partial class CommandBuffer {
  private const string PARALLEL_DEFERRED =
    "The deferred entity was created in a parallel run and can only be used by the Execute call that created it.";

  // A staging buffer belongs to one thread of a parallel run. It is recorded into while other threads record into
  // theirs, so it never writes anything of the World; what it holds is appended to the buffer of the run later.
  private readonly bool _staging;

  // Creations before this position belong to an earlier chunk of the run and are no longer valid targets.
  private int _segmentCreated;

  /// <summary>The World this buffer records for, which is where a parallel run finds its staging buffers.</summary>
  internal World Owner { get; }

  /// <summary>
  ///   Makes room for what is about to be appended, so that appending it cannot fail halfway. The amounts are in
  ///   addition to what the buffer holds.
  /// </summary>
  internal void Reserve(int records, int payloadBytes, int created) {
    RequireRecording(State);
    Storage.EnsureCapacity(checked(Storage.Count + records), checked(Storage.PayloadBytes + payloadBytes));
    ReserveCreated(checked(_deferredCount + created));
  }

  /// <summary>
  ///   Gives the buffer room for this many commands, bytes of values and creations in all, counting what it holds.
  /// </summary>
  internal void KeepRoomFor(int records, int payloadBytes, int created) {
    Storage.EnsureCapacity(records, payloadBytes);
    ReserveCreated(created);
  }

  /// <summary>The current position of the recording.</summary>
  internal CommandMark Mark()
    => new(Storage.Count, Storage.PayloadBytes, _deferredCount);

  /// <summary>
  ///   Starts the part of a staging buffer one chunk records into. Creations recorded before it stop being valid
  ///   targets, so what the chunk records refers to nothing outside it.
  /// </summary>
  internal CommandMark BeginSegment() {
    _segmentCreated = _deferredCount;
    return Mark();
  }

  /// <summary>What was recorded since <paramref name="mark" />.</summary>
  internal CommandSegment Since(CommandMark mark)
    => new(mark.Records, Storage.Count - mark.Records, mark.Payload, Storage.PayloadBytes - mark.Payload,
      mark.Created, _deferredCount - mark.Created);

  /// <summary>
  ///   Appends what another buffer of the same World recorded in <paramref name="segment" />, as if it had been
  ///   recorded here, in the same order. Creations are renumbered to continue the ones of this buffer. The World
  ///   counts the commands now, once. A failure appends nothing.
  /// </summary>
  internal void Append(CommandBuffer source, CommandSegment segment) {
    RequireRecording(State);
    if (!ReferenceEquals(source.Owner, Owner)) {
      throw new ArgumentException("The commands were recorded for another World.", nameof(source));
    }

    if (segment.RecordCount == 0) {
      return;
    }

    // Reserved before anything is appended, so a failure here appends nothing.
    ReserveCreated(checked(_deferredCount + segment.CreatedCount));
    Storage.AppendRange(source.Storage, segment, _deferredCount - segment.Created);
    _deferredCount += segment.CreatedCount;
    // Commands handed between staging buffers are counted when they finally reach a buffer of the World.
    if (!_staging) {
      Owner.OnCommandsRecorded(segment.RecordCount);
    }
  }
}

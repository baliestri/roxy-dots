// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Diagnostics;

namespace Roxy.Entities.Commands;

/// <summary>
///   Owns the record and payload arrays of one command buffer. Logical lengths are published only after every copy
///   succeeded; capacities never shrink.
/// </summary>
internal sealed class CommandStorage {
  private const int MINIMUM_CAPACITY = 8;
  private readonly PreparationFaults? _faults;
  private byte[] _payload = [];
  private CommandRecord[] _records = [];

  internal CommandStorage(PreparationFaults? faults = null)
    => _faults = faults;

  internal int Count { get; private set; }

  internal int PayloadBytes { get; private set; }

  internal int CommandCapacity => _records.Length;

  internal int PayloadCapacity => _payload.Length;

  internal long GrowthEvents { get; private set; }

  internal long TotalRecorded { get; private set; }

  /// <summary>Whether any record holds references, so playback only looks for them when there are some.</summary>
  internal bool HoldsReferences { get; private set; }

  internal void EnsureCapacity(int commandCapacity, int payloadByteCapacity) {
    ArgumentOutOfRangeException.ThrowIfNegative(commandCapacity);
    ArgumentOutOfRangeException.ThrowIfNegative(payloadByteCapacity);
    ArgumentOutOfRangeException.ThrowIfGreaterThan(commandCapacity, Array.MaxLength);
    ArgumentOutOfRangeException.ThrowIfGreaterThan(payloadByteCapacity, Array.MaxLength);
    Reserve(commandCapacity, payloadByteCapacity);
  }

  internal void Append(in CommandRecord record, ReadOnlySpan<byte> payload) {
    if (record.PayloadLength != payload.Length) {
      throw new ArgumentException("Record payload length does not match the payload.", nameof(payload));
    }

    var count = checked(Count + 1);
    var payloadBytes = checked(PayloadBytes + payload.Length);
    Reserve(count, payloadBytes);
    payload.CopyTo(_payload.AsSpan(PayloadBytes));
    _records[Count] = record with { PayloadOffset = PayloadBytes };
    PayloadBytes = payloadBytes;
    Count = count;
    HoldsReferences |= record.HoldsReferences;
    TotalRecorded = SaturatingIncrement(TotalRecorded);
  }

  /// <summary>
  ///   Appends a run of records of another storage with their payload, as if they had been recorded here in the
  ///   same order. Positions of creations are shifted by <paramref name="createdShift" />, the ones in references through
  ///   the shift of their record, and every record must target a creation inside the run, because nothing outside it
  ///   comes along. Lengths are published last, so a failure appends nothing.
  /// </summary>
  internal void AppendRange(CommandStorage source, CommandSegment segment, int createdShift) {
    if (ReferenceEquals(source, this)) {
      throw new ArgumentException("A command storage cannot append its own records.", nameof(source));
    }

    var count = checked(Count + segment.RecordCount);
    var payloadBytes = checked(PayloadBytes + segment.PayloadBytes);
    Reserve(count, payloadBytes);
    source._payload.AsSpan(segment.Payload, segment.PayloadBytes).CopyTo(_payload.AsSpan(PayloadBytes));
    var payloadShift = PayloadBytes - segment.Payload;
    var holdsReferences = false;
    for (var index = 0; index < segment.RecordCount; index++) {
      var record = source._records[segment.Records + index];
      if (record.Deferred != 0 &&
          (record.Deferred <= segment.Created || record.Deferred > segment.Created + segment.CreatedCount)) {
        throw new InvalidOperationException("A recorded command targets a creation outside its segment.");
      }

      _records[Count + index] = record with {
        PayloadOffset = record.PayloadOffset + payloadShift,
        Deferred = record.Deferred == 0 ? 0 : record.Deferred + createdShift,
        ReferenceShift = record.HoldsReferences ? record.ReferenceShift + createdShift : 0
      };
      holdsReferences |= record.HoldsReferences;
    }

    PayloadBytes = payloadBytes;
    Count = count;
    HoldsReferences |= holdsReferences;
    TotalRecorded = long.MaxValue - TotalRecorded < segment.RecordCount
      ? long.MaxValue
      : TotalRecorded + segment.RecordCount;
  }

  internal CommandRecord GetRecord(int index) {
    ArgumentOutOfRangeException.ThrowIfNegative(index);
    ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Count);
    return _records[index];
  }

  /// <summary>The records from a position to the last one.</summary>
  internal ReadOnlySpan<CommandRecord> RecordsFrom(int index)
    => _records.AsSpan(index, Count - index);

  // The span references only the payload array, never the record argument.
  internal ReadOnlySpan<byte> GetPayload(scoped in CommandRecord record) {
    if (record.PayloadOffset < 0 ||
        record.PayloadLength < 0 ||
        record.PayloadOffset > PayloadBytes - record.PayloadLength) {
      throw new ArgumentOutOfRangeException(nameof(record), record, "Record payload is outside the recorded bytes.");
    }

    return _payload.AsSpan(record.PayloadOffset, record.PayloadLength);
  }

  internal void Reset() {
    Count = 0;
    PayloadBytes = 0;
    HoldsReferences = false;
  }

  internal void Dispose() {
    Reset();
    _records = [];
    _payload = [];
  }

  private void Reserve(int commandCapacity, int payloadByteCapacity) {
    // Prepare both candidates before publishing either, so a failed second allocation leaves no partial growth.
    CommandRecord[]? records = null;
    byte[]? payload = null;
    if (commandCapacity > _records.Length) {
      var capacity = Grow(_records.Length, commandCapacity);
      _faults?.Before(PreparationStage.CommandRecords);
      records = new CommandRecord[capacity];
      _records.AsSpan(0, Count).CopyTo(records);
    }

    if (payloadByteCapacity > _payload.Length) {
      var capacity = Grow(_payload.Length, payloadByteCapacity);
      _faults?.Before(PreparationStage.CommandPayload);
      payload = new byte[capacity];
      _payload.AsSpan(0, PayloadBytes).CopyTo(payload);
    }

    if (records is not null) {
      _records = records;
      GrowthEvents = SaturatingIncrement(GrowthEvents);
    }

    if (payload is not null) {
      _payload = payload;
      GrowthEvents = SaturatingIncrement(GrowthEvents);
    }
  }

  private static int Grow(int current, int required) {
    if (required > Array.MaxLength) {
      throw new InvalidOperationException("Command buffer capacity limit exceeded.");
    }

    var doubled = (long)current * 2;
    var capacity = Math.Max(Math.Max(doubled, required), MINIMUM_CAPACITY);
    return (int)Math.Min(capacity, Array.MaxLength);
  }

  private static long SaturatingIncrement(long value)
    => value == long.MaxValue ? value : value + 1;
}

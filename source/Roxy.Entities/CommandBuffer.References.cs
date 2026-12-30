// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Roxy.Entities.Access;
using Roxy.Entities.Commands;
using Roxy.Entities.Registration;
using Roxy.Entities.Serialization;

namespace Roxy.Entities;

public sealed partial class CommandBuffer {
  // The upper half of what every reference has as the id of its World. It has the highest bit, so no World ever has such
  // an id; WorldIdIssuer stops below it. The rest makes it unlikely among small integers and floats, because it is also
  // looked for among the bytes of values.
  private const uint REFERENCE_MARK = 0x9E3779B9;

  private static uint _lastBuffer;

  // The lower half is the number of the buffer. After 2^32 buffers of one process the numbers repeat. A reference of
  // another buffer with the same number, at the same recording and with that many creations, is then taken for one of
  // this buffer.
  private readonly ulong _referenceWorld = (ulong)REFERENCE_MARK << 32 | Interlocked.Increment(ref _lastBuffer);

  // Whether the value being recorded holds a reference; its mapper finds out through MapReference.
  private bool _foundReference;

  // Whether Reference was called in this recording, so a value may hold one that no mapper reaches.
  private bool _gaveReference;

  // Never zero in practice, so the handle is refused as one of another World and not as an invalid one.
  private uint ReferenceGeneration => unchecked((uint)_epoch + 1);

  /// <summary>
  ///   Returns a handle that stands for an entity whose creation is recorded in this buffer, to store in the
  ///   components and buffer elements recorded after it. Playback replaces it with the entity that was created. It
  ///   accepts what a command accepts as its target, and fails in the same way.
  /// </summary>
  /// <remarks>
  ///   <para>
  ///     The handle names no entity, and only means something inside a value recorded by this buffer in the same
  ///     recording; in a parallel system, by the same <c>Execute</c> call. Recording it anywhere else fails.
  ///   </para>
  ///   <para>
  ///     The mapper of the component type finds it, the same one that snapshots use. Modules generate it. For a type
  ///     registered by hand, <see cref="RuntimeBuilder.MapEntityReferences{T}" /> adds it; without one, recording the
  ///     value fails.
  ///   </para>
  /// </remarks>
  public Entity Reference(DeferredEntity deferred) {
    _ = Target(deferred);
    _gaveReference = true;
    return new Entity(_referenceWorld, (uint)deferred.Index, ReferenceGeneration);
  }

  /// <summary>Whether a handle was given out by <see cref="Reference" />, of any buffer.</summary>
  internal static bool IsReference(Entity entity)
    => entity.WorldId >> 32 == REFERENCE_MARK;

  /// <summary>
  ///   What <see cref="EntityReferenceMap" /> does with a reference in a value of this buffer. During playback, it
  ///   becomes the entity created at its position plus <paramref name="shift" />. While recording, it is only checked,
  ///   and <c>default</c> takes its place in the copy.
  /// </summary>
  internal Entity MapReference(Entity entity, int shift) {
    if (State == CommandBufferState.Playing) {
      return ResolveReference(entity, shift);
    }

    if (entity.WorldId != _referenceWorld ||
        entity.Generation != ReferenceGeneration ||
        entity.Index < (uint)_segmentCreated ||
        entity.Index >= (uint)_deferredCount) {
      throw new InvalidOperationException(
        "The value holds a reference to a deferred entity of another command buffer, of an earlier recording, or of another Execute call of a parallel system.");
    }

    _foundReference = true;
    return default;
  }

  // The reference was checked when it was recorded, maybe by another buffer, so only its position matters here.
  private Entity ResolveReference(Entity reference, int shift) {
    var position = reference.Index + shift;
    if (position < 0 ||
        position >= _deferredCount ||
        _created[position] == default) {
      throw new InvalidOperationException("A recorded value refers to a deferred entity that was not created.");
    }

    return _created[position];
  }

  // Whether values about to be recorded need the check. Their bytes are looked at first, for a reference of any buffer
  // at any offset: without the mark there is none, and the mapper does not run. Finding it by chance only runs the check.
  private bool MayHoldReferences(EntityReferenceMapping? mapping, ReadOnlySpan<byte> values)
    => (mapping is not null || _gaveReference) && HoldMark(values);

  // Not inlined, to keep it out of the path of the values that need no search.
  [MethodImpl(MethodImplOptions.NoInlining)]
  private static bool HoldMark(ReadOnlySpan<byte> values) {
    var mark = REFERENCE_MARK;
    return values.IndexOf(MemoryMarshal.AsBytes(new ReadOnlySpan<uint>(in mark))) >= 0;
  }

  // Records values that may hold references. Not inlined, to keep it out of the path of every other value.
  [MethodImpl(MethodImplOptions.NoInlining)]
  private void AppendChecked<T>(in CommandRecord record, EntityReferenceMapping? mapping, ReadOnlySpan<T> values)
    where T : unmanaged
    => Append(record with { HoldsReferences = CheckReferences(mapping, values) }, MemoryMarshal.AsBytes(values));

  // Whether there are references in values about to be recorded, which are left as they are.
  private bool CheckReferences<T>(EntityReferenceMapping? mapping, ReadOnlySpan<T> values) where T : unmanaged {
    _foundReference = false;
    foreach (ref readonly var value in values) {
      var copy = value;
      var bytes = MemoryMarshal.AsBytes(new Span<T>(ref copy));
      mapping?.MapColumn(bytes, new EntityReferenceMap(this, 0));
      // The mapper replaced every reference it reached. One that is left would be stored and never name anything.
      if (_gaveReference &&
          bytes.IndexOf(MemoryMarshal.AsBytes(new ReadOnlySpan<ulong>(in _referenceWorld))) >= 0) {
        throw new InvalidOperationException(
          $"'{typeof(T)}' holds a reference to a deferred entity that its entity reference mapper does not reach, or it has no mapper. Add one with RuntimeBuilder.MapEntityReferences.");
      }
    }

    return _foundReference;
  }

  // Replaces the references where a command that holds some stored them. It runs after the command was applied, so an
  // entity can refer to itself.
  private void MapApplied(AccessToken token, in CommandRecord record) {
    var entity = record.Deferred == 0 ? record.Entity : _created[record.Deferred - 1];
    Owner.MapReferences(token, entity, in record, new EntityReferenceMap(this, record.ReferenceShift));
  }
}

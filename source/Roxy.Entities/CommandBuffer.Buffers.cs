// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.InteropServices;
using Roxy.Entities.Commands;

namespace Roxy.Entities;

public sealed partial class CommandBuffer {
  /// <summary>
  ///   Records the addition of a buffer with a copy of <paramref name="elements" />, taken now. Playback fails with
  ///   <see cref="PlaybackError.ComponentAlreadyPresent" /> when the entity already has it. <see cref="Add{T}(Entity)" />
  ///   adds an empty one.
  /// </summary>
  public void AddBuffer<T>(Entity entity, ReadOnlySpan<T> elements) where T : unmanaged, IBufferElement
    => RecordElements(CommandKind.AddBuffer, Target(entity), elements);

  /// <inheritdoc cref="AddBuffer{T}(Entity, ReadOnlySpan{T})" />
  public void AddBuffer<T>(DeferredEntity entity, ReadOnlySpan<T> elements) where T : unmanaged, IBufferElement
    => RecordElements(CommandKind.AddBuffer, Target(entity), elements);

  /// <summary>
  ///   Records replacing the elements of a buffer with a copy of <paramref name="elements" />, taken now. It never adds
  ///   the buffer: playback fails with <see cref="PlaybackError.ComponentAbsent" /> when the entity lacks it.
  /// </summary>
  public void SetBuffer<T>(Entity entity, ReadOnlySpan<T> elements) where T : unmanaged, IBufferElement
    => RecordElements(CommandKind.SetBuffer, Target(entity), elements);

  /// <inheritdoc cref="SetBuffer{T}(Entity, ReadOnlySpan{T})" />
  public void SetBuffer<T>(DeferredEntity entity, ReadOnlySpan<T> elements) where T : unmanaged, IBufferElement
    => RecordElements(CommandKind.SetBuffer, Target(entity), elements);

  /// <summary>
  ///   Records adding a copy of <paramref name="element" />, taken now, to the end of a buffer. It never adds the
  ///   buffer: playback fails with <see cref="PlaybackError.ComponentAbsent" /> when the entity lacks it.
  /// </summary>
  public void AppendToBuffer<T>(Entity entity, in T element) where T : unmanaged, IBufferElement
    => RecordElements(CommandKind.AppendToBuffer, Target(entity), new ReadOnlySpan<T>(in element));

  /// <inheritdoc cref="AppendToBuffer{T}(Entity, in T)" />
  public void AppendToBuffer<T>(DeferredEntity entity, in T element) where T : unmanaged, IBufferElement
    => RecordElements(CommandKind.AppendToBuffer, Target(entity), new ReadOnlySpan<T>(in element));

  /// <summary>
  ///   Records adding a copy of <paramref name="elements" />, taken now, to the end of a buffer, in order. It never
  ///   adds the buffer: playback fails with <see cref="PlaybackError.ComponentAbsent" /> when the entity lacks it.
  /// </summary>
  public void AppendToBuffer<T>(Entity entity, ReadOnlySpan<T> elements) where T : unmanaged, IBufferElement
    => RecordElements(CommandKind.AppendToBuffer, Target(entity), elements);

  /// <inheritdoc cref="AppendToBuffer{T}(Entity, ReadOnlySpan{T})" />
  public void AppendToBuffer<T>(DeferredEntity entity, ReadOnlySpan<T> elements) where T : unmanaged, IBufferElement
    => RecordElements(CommandKind.AppendToBuffer, Target(entity), elements);

  private void RecordElements<T>(CommandKind kind, (Entity Entity, int Deferred) target, ReadOnlySpan<T> elements)
    where T : unmanaged, IBufferElement {
    var component = Owner.ResolveRecordedComponent<T>();
    var payload = MemoryMarshal.AsBytes(elements);
    if (MayHoldReferences(component.References, payload)) {
      AppendChecked(Record(kind, target, component.Id, payload.Length), component.References, elements);
      return;
    }

    Append(Record(kind, target, component.Id, payload.Length), payload);
  }
}

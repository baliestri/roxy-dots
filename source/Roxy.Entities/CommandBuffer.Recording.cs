// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Roxy.Entities.Commands;
using Roxy.Entities.Registration;

namespace Roxy.Entities;

public sealed partial class CommandBuffer {
  /// <summary>Records an Add that initializes data with zero bytes at playback, without running a constructor.</summary>
  public void Add<T>(Entity entity) where T : unmanaged, IComponent
    => RecordWithoutValue<T>(CommandKind.AddDefault, Target(entity));

  /// <inheritdoc cref="Add{T}(Entity)" />
  public void Add<T>(DeferredEntity entity) where T : unmanaged, IComponent
    => RecordWithoutValue<T>(CommandKind.AddDefault, Target(entity));

  /// <summary>Records an Add with a shallow copy of <paramref name="value" />; tags are rejected.</summary>
  public void Add<T>(Entity entity, in T value) where T : unmanaged, IComponent
    => RecordValue(CommandKind.AddValue, Target(entity), in value);

  /// <inheritdoc cref="Add{T}(Entity, in T)" />
  public void Add<T>(DeferredEntity entity, in T value) where T : unmanaged, IComponent
    => RecordValue(CommandKind.AddValue, Target(entity), in value);

  /// <summary>
  ///   Records the removal of <typeparamref name="T" />. Playback fails with
  ///   <see cref="PlaybackError.ComponentAbsent" /> when the entity lacks it.
  /// </summary>
  public void Remove<T>(Entity entity) where T : unmanaged, IComponent
    => RecordWithoutValue<T>(CommandKind.Remove, Target(entity));

  /// <inheritdoc cref="Remove{T}(Entity)" />
  public void Remove<T>(DeferredEntity entity) where T : unmanaged, IComponent
    => RecordWithoutValue<T>(CommandKind.Remove, Target(entity));

  /// <summary>Records an in-place write with a shallow copy of <paramref name="value" />; it never adds components.</summary>
  public void Set<T>(Entity entity, in T value) where T : unmanaged, IComponent
    => RecordValue(CommandKind.Set, Target(entity), in value);

  /// <inheritdoc cref="Set{T}(Entity, in T)" />
  public void Set<T>(DeferredEntity entity, in T value) where T : unmanaged, IComponent
    => RecordValue(CommandKind.Set, Target(entity), in value);

  /// <summary>
  ///   Records enabling or disabling <typeparamref name="T" />, applied in recorded order. It moves no entity, and
  ///   playback fails with <see cref="PlaybackError.ComponentAbsent" /> when the entity lacks the component.
  /// </summary>
  public void SetEnabled<T>(Entity entity, bool enabled) where T : unmanaged, IEnableableComponent
    => RecordWithoutValue<T>(enabled ? CommandKind.Enable : CommandKind.Disable, Target(entity));

  /// <inheritdoc cref="SetEnabled{T}(Entity, bool)" />
  public void SetEnabled<T>(DeferredEntity entity, bool enabled) where T : unmanaged, IEnableableComponent
    => RecordWithoutValue<T>(enabled ? CommandKind.Enable : CommandKind.Disable, Target(entity));

  /// <summary>
  ///   Records the destruction of an entity together with its components. The ones that implement
  ///   <see cref="ICleanupComponent" /> stay until they are removed.
  /// </summary>
  public void Destroy(Entity entity)
    => Append(Record(CommandKind.Destroy, Target(entity), default, 0), []);

  /// <inheritdoc cref="Destroy(Entity)" />
  public void Destroy(DeferredEntity entity)
    => Append(Record(CommandKind.Destroy, Target(entity), default, 0), []);

  /// <summary>Validates the buffer state and an existing entity as the target of a command.</summary>
  private (Entity Entity, int Deferred) Target(Entity entity) {
    RequireRecording(State);
    Owner.EnsureCommandRecording(entity);
    return (entity, 0);
  }

  /// <summary>
  ///   Validates the buffer state and a deferred entity as the target of a command. Only a creation of the current
  ///   recording of this buffer is accepted; whether the entity is still alive is decided at playback.
  /// </summary>
  private (Entity Entity, int Deferred) Target(DeferredEntity deferred) {
    RequireRecording(State);
    Owner.EnsureCommandRecording();
    if (deferred.Owner is null) {
      throw new InvalidOperationException("Deferred entity is invalid.");
    }

    if (!ReferenceEquals(deferred.Owner, this)) {
      throw deferred.Owner._staging
        ? new InvalidOperationException(PARALLEL_DEFERRED)
        : new ArgumentException("Deferred entity belongs to another command buffer.", nameof(deferred));
    }

    if (!BelongsToRecording(deferred)) {
      throw new InvalidOperationException(_staging
        ? PARALLEL_DEFERRED
        : "Deferred entity belongs to an earlier recording of this command buffer.");
    }

    // In a parallel run, a creation of an earlier chunk is left behind when its commands are handed over.
    if (deferred.Index < _segmentCreated) {
      throw new InvalidOperationException(PARALLEL_DEFERRED);
    }

    return (default, deferred.Index + 1);
  }

  private void RecordWithoutValue<T>(CommandKind kind, (Entity Entity, int Deferred) target)
    where T : unmanaged, IComponent {
    RegisteredComponent.ThrowIfReserved<T>();
    var component = Owner.ResolveRecordedComponent<T>();
    Append(Record(kind, target, component.Id, 0), []);
  }

  // Inlined because every recorded value goes through it: as a call, recording one costs about 5 ns more. The JIT did so by
  // itself before the method looked for references.
  [MethodImpl(MethodImplOptions.AggressiveInlining)]
  private void RecordValue<T>(CommandKind kind, (Entity Entity, int Deferred) target, in T value)
    where T : unmanaged, IComponent {
    var component = Owner.ResolveRecordedComponent<T>();
    if (component.IsTag) {
      throw new InvalidOperationException("Tags have no data storage.");
    }

    if (component.IsBuffer) {
      throw RegisteredComponent.BufferUsedAsValue();
    }

    var snapshot = value;
    var payload = MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(ref snapshot, 1));
    if (MayHoldReferences(component.References, payload)) {
      AppendChecked(Record(kind, target, component.Id, payload.Length), component.References,
        new ReadOnlySpan<T>(in snapshot));
      return;
    }

    Append(Record(kind, target, component.Id, payload.Length), payload);
  }

  private static CommandRecord Record(CommandKind kind, (Entity Entity, int Deferred) target,
    ComponentTypeId component, int payloadLength)
    => new(kind, target.Entity, component, 0, payloadLength) { Deferred = target.Deferred };

  private void Append(in CommandRecord record, ReadOnlySpan<byte> payload) {
    Storage.Append(in record, payload);
    // A staging buffer is recorded into by one thread while others record into theirs; the World counts its
    // commands when they are appended to the buffer of the run.
    if (!_staging) {
      Owner.OnCommandRecorded();
    }
  }
}

// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Access;
using Roxy.Entities.Commands;
using Roxy.Entities.Dispatch;
using Roxy.Entities.Registration;
using Roxy.Entities.Serialization;
using Roxy.Entities.Storage;

namespace Roxy.Entities;

public sealed partial class World {
  private CommandStaging? _staging;

  /// <summary>Total commands recorded by every buffer of this World; saturates instead of overflowing.</summary>
  internal long RecordedCommandCount { get; private set; }

  /// <summary>Total recorded commands applied by playback in this World; saturates instead of overflowing.</summary>
  internal long ExecutedCommandCount { get; private set; }

  /// <summary>
  ///   The staging buffers parallel runs rent before their commands reach a buffer of this World. Created when the
  ///   first such run needs them; several runs may hold sets at the same time.
  /// </summary>
  internal CommandStaging Staging {
    get
    {
      EnsureAlive();
      // Two runs of a batch may ask first at the same time; one of them creates it.
      if (Volatile.Read(ref _staging) is { } staging) {
        return staging;
      }

      var created = new CommandStaging(this);
      return Interlocked.CompareExchange(ref _staging, created, null) ?? created;
    }
  }

  /// <summary>Creates a buffer bound to this World. Capacities are absolute totals and never shrink.</summary>
  public CommandBuffer CreateCommandBuffer(int commandCapacity = 0, int payloadByteCapacity = 0) {
    EnsureAlive();
    var storage = new CommandStorage(_faults);
    storage.EnsureCapacity(commandCapacity, payloadByteCapacity);
    return new CommandBuffer(this, storage);
  }

  /// <summary>
  ///   Creates a buffer one thread of a parallel run records into. It has no failpoints and writes nothing of
  ///   this World while it records, so several can be recorded into at the same time.
  /// </summary>
  internal CommandBuffer CreateStagingBuffer() {
    EnsureAlive();
    return new CommandBuffer(this, new CommandStorage(), true);
  }

  internal AccessToken AcquireStructural() {
    EnsureAlive();
    return _access.Acquire(AccessKind.Structural);
  }

  /// <summary>
  ///   Validates the World lifetime and the handle shape for recording. Liveness is decided at playback, so a stale
  ///   handle of this World is accepted.
  /// </summary>
  internal void EnsureCommandRecording(Entity entity) {
    EnsureAlive();
    if (entity.WorldId == 0 ||
        entity.Generation == 0) {
      throw new InvalidOperationException("Entity handle is invalid.");
    }

    if (entity.WorldId != Id) {
      throw new ArgumentException("Entity belongs to another World.", nameof(entity));
    }
  }

  /// <summary>Validates the World lifetime for recording a command that targets no existing entity.</summary>
  internal void EnsureCommandRecording()
    => EnsureAlive();

  internal RegisteredComponent ResolveRecordedComponent<T>() where T : unmanaged, IComponent {
    EnsureAlive();
    return _components.Resolve<T>();
  }

  internal void OnCommandRecorded()
    => RecordedCommandCount = RecordedCommandCount == long.MaxValue ? long.MaxValue : RecordedCommandCount + 1;

  /// <summary>Counts commands that reached a buffer of this World all at once, appended from a staging buffer.</summary>
  internal void OnCommandsRecorded(int count)
    => RecordedCommandCount = long.MaxValue - RecordedCommandCount < count
      ? long.MaxValue
      : RecordedCommandCount + count;

  internal void OnCommandsExecuted(int count)
    => ExecutedCommandCount = long.MaxValue - ExecutedCommandCount < count
      ? long.MaxValue
      : ExecutedCommandCount + count;

  /// <summary>
  ///   Applies one recorded operation under an already active structural token. Semantic outcomes are returned;
  ///   malformed records, foreign entities and unauthorized tokens are internal defects and throw.
  /// </summary>
  internal PlaybackError ApplyRecorded(AccessToken token, in CommandRecord record, ReadOnlySpan<byte> payload) {
    EnsureAlive();
    _access.EnsureActive(token, AccessKind.Structural);
    var component = ResolveAppliedComponent(in record, payload);
    var entity = record.Entity;
    if (entity.WorldId == 0 ||
        entity.Generation == 0) {
      return PlaybackError.InvalidEntity;
    }

    if (entity.WorldId != Id) {
      throw new ArgumentException("Recorded entity belongs to another World.", nameof(record));
    }

    if (!_entities.TryLocate(entity.Index, entity.Generation, out var location)) {
      return PlaybackError.EntityNotAlive;
    }

    if (record.Kind != CommandKind.Destroy &&
        FindPresenceError(_chunks.Resolve(location.ChunkId).Archetype, record.Kind, component.Id) is var error &&
        error != PlaybackError.None) {
      return error;
    }

    switch (record.Kind) {
      case CommandKind.AddDefault:
        AddUnderAccess(token, entity, component, [], false);
        break;
      case CommandKind.AddValue:
        AddUnderAccess(token, entity, component, payload, true);
        break;
      case CommandKind.Remove:
        RemoveUnderAccess(token, entity, component);
        break;
      case CommandKind.Set:
        SetUnderAccess(token, entity, component, payload);
        break;
      case CommandKind.Destroy:
        return TryDestroyUnderAccess(token, entity) ? PlaybackError.None : PlaybackError.EntityNotAlive;
      case CommandKind.Enable or CommandKind.Disable:
        SetEnabledUnderAccess(token, entity, component, record.Kind == CommandKind.Enable);
        break;
      case CommandKind.AddBuffer:
        AddBufferUnderAccess(token, entity, component, payload);
        break;
      case CommandKind.SetBuffer or CommandKind.AppendToBuffer:
        ChangeBufferUnderAccess(token, entity, component, payload, record.Kind == CommandKind.AppendToBuffer);
        break;
      default:
        throw new ArgumentOutOfRangeException(nameof(record), record.Kind, "Unknown command kind.");
    }

    return PlaybackError.None;
  }

  /// <summary>
  ///   Clones an entity for a recorded command, under an already active structural token. Fails without creating anything
  ///   when it is not alive.
  /// </summary>
  internal PlaybackError CloneRecorded(AccessToken token, Entity source, out Entity copy) {
    ValidateCreation(token);
    copy = default;
    // The handle was validated when it was recorded, or comes from a creation of the same buffer.
    if (!Exists(source)) {
      return PlaybackError.EntityNotAlive;
    }

    copy = CloneUnderAccess(source, RequireLocation(source));
    return PlaybackError.None;
  }

  /// <summary>
  ///   Runs the mapper of a component on what a command that was just applied stored: the value, or the elements it
  ///   added to a buffer. The column was stamped by the command.
  /// </summary>
  internal unsafe void MapReferences(AccessToken token, Entity entity, in CommandRecord record,
    EntityReferenceMap map) {
    _access.EnsureActive(token, AccessKind.Structural);
    var component = _components.Resolve(record.Component);
    var location = RequireLocation(entity);
    var chunk = _chunks.Resolve(location.ChunkId);
    var address = chunk.AddressOf(chunk.Archetype.Layout.GetColumn(component.Id), checked((int)location.Row));
    var values = component.IsBuffer
      ? BufferMemory.LastElements((BufferHeader*)address, component.ElementSize, record.PayloadLength)
      : new Span<byte>((void*)address, record.PayloadLength);
    component.References?.MapColumn(values, map);
  }

  // Adding needs a component to be absent, and everything else needs it to be present.
  private static PlaybackError FindPresenceError(Archetype archetype, CommandKind kind, ComponentTypeId component) {
    var adds = kind is CommandKind.AddDefault or CommandKind.AddValue or CommandKind.AddBuffer;
    var present = archetype.Contains(component);
    // An entity that awaits cleanup is dead for everything but the components it still has.
    if (archetype.IsAwaitingCleanup &&
        (adds || !present)) {
      return PlaybackError.EntityNotAlive;
    }

    return adds != present ? PlaybackError.None
      : adds ? PlaybackError.ComponentAlreadyPresent
      : PlaybackError.ComponentAbsent;
  }

  private RegisteredComponent ResolveAppliedComponent(in CommandRecord record, ReadOnlySpan<byte> payload) {
    if (record.PayloadOffset < 0 ||
        record.PayloadLength != payload.Length) {
      throw new ArgumentException("Recorded payload does not match its record.", nameof(payload));
    }

    switch (record.Kind) {
      case CommandKind.Destroy:
        if (record.Component != default ||
            !payload.IsEmpty) {
          throw new ArgumentException("Destroy records carry no component or payload.", nameof(record));
        }

        return default;
      case CommandKind.AddDefault or CommandKind.Remove or CommandKind.Enable or CommandKind.Disable:
      {
        var component = _components.Resolve(record.Component);
        if (!payload.IsEmpty) {
          throw new ArgumentException("Operations without a value carry no payload.", nameof(payload));
        }

        return component;
      }
      case CommandKind.AddValue or CommandKind.Set:
      {
        var component = _components.Resolve(record.Component);
        if (!component.IsValue ||
            payload.Length != component.StorageSize) {
          throw new ArgumentException("Recorded value does not match the component storage.", nameof(payload));
        }

        return component;
      }
      case CommandKind.AddBuffer or CommandKind.SetBuffer or CommandKind.AppendToBuffer:
      {
        var component = _components.Resolve(record.Component);
        if (!component.IsBuffer ||
            payload.Length % component.ElementSize != 0) {
          throw new ArgumentException("Recorded elements do not match the buffer.", nameof(payload));
        }

        return component;
      }
      default:
        throw new ArgumentOutOfRangeException(nameof(record), record.Kind, "Unknown command kind.");
    }
  }
}

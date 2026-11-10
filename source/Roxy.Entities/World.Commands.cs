// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under zlib license.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Access;
using Roxy.Entities.Commands;
using Roxy.Entities.Registration;

namespace Roxy.Entities;

public sealed partial class World {
  internal AccessToken AcquireStructural() {
    EnsureAlive();
    return _access.Acquire(AccessKind.Structural);
  }

  /// <summary>
  ///   Applies one recorded operation under an already active structural token. Semantic outcomes are returned;
  ///   malformed records, foreign entities and unauthorized tokens are internal defects and throw.
  /// </summary>
  internal PlaybackError ApplyRecorded(AccessToken token, in CommandRecord record, ReadOnlySpan<byte> payload) {
    EnsureAlive();
    _access.EnsureActive(token, AccessKind.Structural);
    var component = ResolveRecordedComponent(in record, payload);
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

    if (record.Kind != CommandKind.Destroy) {
      var present = _chunks.Resolve(location.ChunkId).Archetype.Contains(component.Id);
      if (record.Kind is CommandKind.AddDefault or CommandKind.AddValue) {
        if (present) {
          return PlaybackError.ComponentAlreadyPresent;
        }
      }
      else if (!present) {
        return PlaybackError.ComponentAbsent;
      }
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
        DestroyUnderAccess(token, entity);
        break;
      default:
        throw new ArgumentOutOfRangeException(nameof(record), record.Kind, "Unknown command kind.");
    }

    return PlaybackError.None;
  }

  private RegisteredComponent ResolveRecordedComponent(in CommandRecord record, ReadOnlySpan<byte> payload) {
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
      case CommandKind.AddDefault or CommandKind.Remove:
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
        if (component.IsTag ||
            payload.Length != component.StorageSize) {
          throw new ArgumentException("Recorded value does not match the component storage.", nameof(payload));
        }

        return component;
      }
      default:
        throw new ArgumentOutOfRangeException(nameof(record), record.Kind, "Unknown command kind.");
    }
  }
}

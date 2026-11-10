// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under zlib license.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.InteropServices;
using Roxy.Entities.Commands;

namespace Roxy.Entities;

public sealed partial class CommandBuffer {
  /// <summary>Records an Add that initializes data with zero bytes at playback, without running a constructor.</summary>
  public void Add<T>(Entity entity) where T : unmanaged, IComponent
    => RecordWithoutValue<T>(CommandKind.AddDefault, entity);

  /// <summary>Records an Add with a shallow copy of <paramref name="value" />; tags are rejected.</summary>
  public void Add<T>(Entity entity, in T value) where T : unmanaged, IComponent
    => RecordValue(CommandKind.AddValue, entity, in value);

  public void Remove<T>(Entity entity) where T : unmanaged, IComponent
    => RecordWithoutValue<T>(CommandKind.Remove, entity);

  /// <summary>Records an in-place write with a shallow copy of <paramref name="value" />; it never adds components.</summary>
  public void Set<T>(Entity entity, in T value) where T : unmanaged, IComponent
    => RecordValue(CommandKind.Set, entity, in value);

  public void Destroy(Entity entity) {
    RequireRecording(State);
    _owner.EnsureCommandRecording(entity);
    Append(new CommandRecord(CommandKind.Destroy, entity, default, 0, 0), []);
  }

  private void RecordWithoutValue<T>(CommandKind kind, Entity entity) where T : unmanaged, IComponent {
    RequireRecording(State);
    _owner.EnsureCommandRecording(entity);
    var component = _owner.ResolveRecordedComponent<T>();
    Append(new CommandRecord(kind, entity, component.Id, 0, 0), []);
  }

  private void RecordValue<T>(CommandKind kind, Entity entity, in T value) where T : unmanaged, IComponent {
    RequireRecording(State);
    _owner.EnsureCommandRecording(entity);
    var component = _owner.ResolveRecordedComponent<T>();
    if (component.IsTag) {
      throw new InvalidOperationException("Tags have no data storage.");
    }

    var snapshot = value;
    var payload = MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(ref snapshot, 1));
    Append(new CommandRecord(kind, entity, component.Id, 0, payload.Length), payload);
  }

  private void Append(in CommandRecord record, ReadOnlySpan<byte> payload) {
    Storage.Append(in record, payload);
    _owner.OnCommandRecorded();
  }
}

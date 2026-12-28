// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Roxy.Entities.Access;
using Roxy.Entities.Commands;
using Roxy.Entities.Storage;

namespace Roxy.Entities;

public sealed partial class World {
  // The rows of the last creation of many. Only one can be held at a time, so they are kept here and used again.
  private readonly List<ChunkRows> _createdRows = [];

  // The memory of the buffers of a creation that has not happened yet.
  private readonly BufferReservations _reservedBuffers;

  /// <summary>
  ///   Starts describing a set of components, to create entities that have all of them from the start. The blueprint
  ///   belongs to this World.
  /// </summary>
  public BlueprintBuilder Blueprint() {
    EnsureAlive();
    return new BlueprintBuilder(this);
  }

  /// <summary>Resolves the archetype of a set and keeps the first values. Fails while any access is active.</summary>
  internal EntityBlueprint PrepareBlueprint(ReadOnlySpan<TemplateComponent> components) {
    var token = AcquireCreation();
    try {
      var set = _creations.Empty;
      foreach (var component in components)
        set = _creations.Extend(set, component.Component.Id) ??
              throw new ArgumentException("A component is repeated.", nameof(components));

      return new EntityBlueprint(this, new CreationTemplate(_creations.Prepare(set).Destination, components));
    }
    finally {
      _access.Release(token);
    }
  }

  internal AccessToken AcquireCreation() {
    EnsureAlive();
    return _access.Acquire(AccessKind.Structural);
  }

  internal void ValidateCreation(AccessToken token) {
    EnsureAlive();
    _access.EnsureActive(token, AccessKind.Structural);
  }

  /// <summary>Creates an entity from a template under an already active structural token.</summary>
  internal CreatedRow CreateUnderAccess(AccessToken token, CreationTemplate template) {
    ValidateCreation(token);
    if (template.HasOutsideBuffers) {
      return CreateWithBuffers(template);
    }

    using var append = _chunks.PrepareAppend(template.Destination);
    // Reserved last, so that a failure consumes no slot.
    var slot = _entities.Reserve();
    template.Write(append.Chunk, append.Row, 1);
    return new CreatedRow(PublishCreation(slot, append), append.Chunk, append.Row);
  }

  // Creates an entity with elements outside its chunk. Their memory is reserved first.
  private CreatedRow CreateWithBuffers(CreationTemplate template) {
    try {
      template.Reserve(_reservedBuffers, 1);
      using var append = _chunks.PrepareAppend(template.Destination);
      var slot = _entities.Reserve();
      // Nothing from here on allocates or fails.
      template.Write(append.Chunk, append.Row, 1);
      template.PlaceOutside(_reservedBuffers, new ChunkRows(append.Chunk, append.Row, 1), 0, 1);
      _reservedBuffers.Commit();
      return new CreatedRow(PublishCreation(slot, append), append.Chunk, append.Row);
    }
    finally {
      _reservedBuffers.Cancel();
    }
  }

  /// <summary>
  ///   Creates entities from a template, or none when it fails, and returns the access that shows them through
  ///   <see cref="CreatedRows" />.
  /// </summary>
  internal AccessToken CreateMany(CreationTemplate template, int count) {
    EnsureAlive();
    ArgumentOutOfRangeException.ThrowIfNegative(count);
    var token = _access.Acquire(AccessKind.Structural);
    var created = false;
    try {
      _entities.EnsureReservations(count);
      template.Reserve(_reservedBuffers, count);
      _chunks.AppendRows(template.Destination, count, _createdRows);
      // Nothing from here on allocates or fails.
      var first = 0;
      foreach (var rows in _createdRows) {
        template.Write(rows.Chunk, rows.First, rows.Count);
        template.PlaceOutside(_reservedBuffers, rows, first, count);
        first += rows.Count;
        for (var row = rows.First; row < rows.First + rows.Count; row++) {
          var slot = _entities.Reserve();
          rows.Chunk.WriteEntity(row, new Entity(Id, slot.Index, slot.Generation));
          _entities.Publish(slot, new EntityLocation(rows.Chunk.Id, checked((uint)row)));
        }

        rows.Chunk.StampAll(ChangeVersion);
      }

      _reservedBuffers.Commit();
      created = true;
      return token;
    }
    finally {
      if (!created) {
        _reservedBuffers.Cancel();
        _access.Release(token);
      }
    }
  }

  /// <summary>The rows of the creation of many that holds this token.</summary>
  internal ReadOnlySpan<ChunkRows> CreatedRows(AccessToken token) {
    ValidateCreation(token);
    return CollectionsMarshal.AsSpan(_createdRows);
  }

  /// <summary>
  ///   Creates the entity of the creation recorded at <paramref name="index" /> together with the components recorded
  ///   right after it, under an already active structural token. Returns how many commands that applied. Zero means
  ///   that nothing was applied, because nothing can be joined to the creation or because joining it failed; the
  ///   commands are then applied one by one, which decides what is reported.
  /// </summary>
  internal int CreateRecorded(AccessToken token, CommandStorage commands, int index, out Entity entity) {
    EnsureAlive();
    _access.EnsureActive(token, AccessKind.Structural);
    entity = default;
    var commitStarted = false;
    try {
      var following = commands.RecordsFrom(index + 1);
      var set = FindRecordedSet(following, commands.RecordsFrom(index)[0].Deferred);
      if (set.Count == 0) {
        return 0;
      }

      var plan = _creations.Prepare(set);
      var additions = following[..set.Count];
      if (!Prepare(plan, additions, commands)) {
        _reservedBuffers.Cancel();
        return 0;
      }

      using var append = _chunks.PrepareAppend(plan.Destination);
      var slot = _entities.Reserve();
      // Nothing from here on allocates or fails.
      commitStarted = true;
      WriteRecorded(plan, additions, commands, append);
      foreach (var column in plan.Destination.Layout.EnableColumns)
        append.Chunk.SetEnabled(column, append.Row, true);

      entity = PublishCreation(slot, append);
      return set.Count + 1;
    }
    catch (Exception) when (!commitStarted) {
      _reservedBuffers.Cancel();
      return 0;
    }
  }

  // Every component of the row has been written. Arriving in a chunk counts as a change of all of them.
  // Inlined because every creation goes through it: as a call it costs about 5% of a grouped playback.
  [MethodImpl(MethodImplOptions.AggressiveInlining)]
  private Entity PublishCreation(EntityReservation slot, AppendReservation append) {
    var entity = new Entity(Id, slot.Index, slot.Generation);
    append.Publish(entity);
    append.Chunk.StampAll(ChangeVersion);
    _entities.Publish(slot, new EntityLocation(append.Chunk.Id, checked((uint)append.Row)));
    return entity;
  }

  // The components added to the created entity, up to the first command that is anything else. A component the set
  // already has ends it too, so that the command fails on its own.
  private CreationSet FindRecordedSet(ReadOnlySpan<CommandRecord> following, int deferred) {
    var set = _creations.Empty;
    foreach (ref readonly var record in following) {
      if (record.Deferred != deferred ||
          record.Kind is not (CommandKind.AddDefault or CommandKind.AddValue or CommandKind.AddBuffer) ||
          _creations.Extend(set, record.Component) is not { } extended) {
        break;
      }

      set = extended;
    }

    return set;
  }

  // Checks what is supplied to each component, and reserves memory for the elements that do not fit in the row.
  private bool Prepare(CreationPlan plan, ReadOnlySpan<CommandRecord> additions, CommandStorage commands) {
    var columns = plan.Columns;
    for (var index = 0; index < additions.Length; index++) {
      if (additions[index].Kind == CommandKind.AddBuffer) {
        if (!PrepareElements(plan.Buffers[index], commands.GetPayload(in additions[index]))) {
          return false;
        }

        continue;
      }

      var supplied = additions[index].Kind == CommandKind.AddValue;
      if (additions[index].PayloadLength != (supplied ? columns[index].Size : 0) ||
          supplied && columns[index].Size == 0) {
        return false;
      }
    }

    return true;
  }

  private bool PrepareElements(CreationPlan.Elements buffer, ReadOnlySpan<byte> elements) {
    if (buffer.Size == 0 ||
        elements.Length % buffer.Size != 0) {
      return false;
    }

    if (!buffer.FitInline(elements.Length)) {
      _reservedBuffers.Add(elements);
    }

    return true;
  }

  private unsafe void WriteRecorded(CreationPlan plan, ReadOnlySpan<CommandRecord> additions,
    CommandStorage commands, AppendReservation append) {
    var columns = plan.Columns;
    var reserved = 0;
    for (var index = 0; index < additions.Length; index++) {
      var column = columns[index];
      if (column.Size == 0) {
        continue;
      }

      var address = (void*)(append.Chunk.Payload.Address + column.Offset + append.Row * column.Size);
      // The payload is not cleared between uses, so a component without a value is written too.
      if (additions[index].Kind == CommandKind.AddValue) {
        commands.GetPayload(in additions[index]).CopyTo(new Span<byte>(address, column.Size));
      }
      else if (additions[index].Kind == CommandKind.AddDefault) {
        NativeMemory.Clear(address, (nuint)column.Size);
      }
      else {
        WriteElements(plan.Buffers[index], commands.GetPayload(in additions[index]), (BufferHeader*)address,
          ref reserved);
      }
    }

    if (reserved != 0) {
      _reservedBuffers.Commit();
    }
  }

  private unsafe void WriteElements(CreationPlan.Elements buffer, ReadOnlySpan<byte> elements, BufferHeader* header,
    ref int reserved) {
    *header = new BufferHeader { Length = elements.Length / buffer.Size };
    if (buffer.FitInline(elements.Length)) {
      elements.CopyTo(new Span<byte>(header + 1, elements.Length));
      return;
    }

    header->Address = _reservedBuffers.AddressOf(reserved++);
    header->OutsideCapacity = header->Length;
  }
}

// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.InteropServices;
using Roxy.Entities.Registration;
using Roxy.Entities.Serialization;

namespace Roxy.Entities.Storage;

/// <summary>
///   An entity and the ones its links lead to, on their way to being copied. They are listed first, then everything the
///   copies need is reserved and written, and then the copies are published without anything left that can fail. A World
///   keeps one, whose lists are used again, and uses it under exclusive access.
/// </summary>
internal sealed class ClonedRows(
  ulong worldId,
  ChunkStore store,
  EntityTable entities,
  ComponentRegistry components,
  TransitionPlanner transitions,
  BufferReservations buffers
) {
  /// <summary>Stands for the number of a copy in a map that only lists the entities it is given.</summary>
  private const int LISTING = -1;

  private readonly List<Destination> _destinations = [];

  // The copies of the first member, then those of the second. Only filled when a mapper may ask for them.
  private readonly List<Entity> _handles = [];

  // The position of each member by the index of its entity, which no other living one has. Empty without links.
  private readonly Dictionary<uint, int> _indices = [];
  private readonly List<Member> _members = [];
  private readonly List<ChunkRows> _reserved = [];
  private int _copies;
  private bool _hasMappers;
  private bool _hasSlots;
  private bool _isReplaced;

  /// <summary>The first copy of the entity that was asked for, after <see cref="Publish" />.</summary>
  internal Entity FirstCopy => _reserved[0].Chunk.ReadEntity(_reserved[0].First);

  private Span<Member> Members => CollectionsMarshal.AsSpan(_members);

  /// <summary>
  ///   Lists a living entity and, when it has links, everything they lead to. The mappers of links run on the values of the
  ///   World, and get every handle back unchanged.
  /// </summary>
  internal void Find(Entity source, ChunkDescriptor chunk, int row) {
    _members.Add(new Member { Entity = source, Chunk = chunk, Row = row });
    if (!chunk.Archetype.HasLinks) {
      return;
    }

    _indices.Add(source.Index, 0);
    // The list grows while the links are followed.
    var next = 0;
    while (next < _members.Count) Follow(_members[next++]);
  }

  /// <summary>
  ///   Reserves and writes a number of copies of every member. When it fails, or to give up, <see cref="Cancel" /> gives
  ///   back what it reserved. Mappers run on the copies, which are not part of the World yet.
  /// </summary>
  internal void Prepare(int copies) {
    _copies = copies;
    ReserveRows();
    foreach (ref readonly var member in Members) ReserveBuffers(in member);
    var total = checked(_members.Count * copies);
    if (_hasMappers) {
      _handles.EnsureCapacity(total);
    }

    entities.EnsureReservations(total);
    // From here on only a mapper can fail.
    _hasSlots = true;
    var block = 0;
    foreach (ref readonly var member in Members) {
      WriteEntities(in member);
      WriteComponents(in member, ref block);
    }

    if (_hasMappers) {
      foreach (ref readonly var member in Members) MapReferences(in member);
    }
  }

  /// <summary>Adds the rows with the copies of the entity that was asked for.</summary>
  internal void ListCopies(List<ChunkRows> rows) {
    foreach (var run in RunsOf(in Members[0])) rows.Add(run);
  }

  /// <summary>Makes the copies part of the World, stamped as changed. Nothing in it allocates or fails.</summary>
  internal void Publish(ulong version) {
    store.PublishRows(_reserved);
    foreach (var (chunk, first, count) in _reserved) {
      var row = (uint)first;
      foreach (var entity in chunk.EntitiesAt(first, count))
        entities.Publish(new EntityReservation(entity.Index, entity.Generation), new EntityLocation(chunk.Id, row++));
      chunk.StampAll(version);
    }

    buffers.Commit();
    _hasSlots = false;
  }

  /// <summary>Gives back what was reserved and not published, and forgets the entities.</summary>
  internal void Cancel() {
    if (_hasSlots) {
      CancelSlots();
    }

    buffers.Cancel();
    store.CancelRows();
    // One by one, because clearing takes as long as the largest group ever cloned was big.
    if (_indices.Count != 0) {
      foreach (ref readonly var member in Members) _indices.Remove(member.Entity.Index);
    }

    _members.Clear();
    _destinations.Clear();
    _reserved.Clear();
    _handles.Clear();
    _hasMappers = false;
  }

  /// <summary>
  ///   What <see cref="EntityReferenceMap" /> does with a handle. In a copy, one that names a member becomes the copy of
  ///   that member with the same number. While the links are followed, it is listed and returned unchanged.
  /// </summary>
  internal Entity Map(Entity entity, int copy) {
    if (entity.WorldId != worldId) {
      return entity;
    }

    if (copy == LISTING) {
      List(entity);
      return entity;
    }

    var member = 0;
    if (_members.Count != 1 &&
        !_indices.TryGetValue(entity.Index, out member) ||
        _members[member].Entity != entity) {
      return entity;
    }

    _isReplaced = true;
    return _handles[member * _copies + copy];
  }

  private Runs RunsOf(ref readonly Member member)
    => new(CollectionsMarshal.AsSpan(_reserved)[member.FirstRun..], member.Skipped, _copies);

  // Disabled links count too. A link that is a tag has no column, and names nothing.
  private unsafe void Follow(Member member) {
    var archetype = member.Chunk.Archetype;
    if (!archetype.HasLinks) {
      return;
    }

    foreach (var column in archetype.Layout.Columns) {
      var component = components.Resolve(column.Id);
      if (component.IsLink) {
        MapRow(in component, (byte*)member.Chunk.AddressOf(column, member.Row), LISTING);
      }
    }
  }

  private void List(Entity entity) {
    if (!entities.TryLocate(entity.Index, entity.Generation, out var location)) {
      return;
    }

    var chunk = store.Resolve(location.ChunkId);
    // Room for the member first: without it, a failure would leave an index that Cancel does not find.
    _members.EnsureCapacity(_members.Count + 1);
    if (!chunk.Archetype.IsAwaitingCleanup &&
        _indices.TryAdd(entity.Index, _members.Count)) {
      _members.Add(new Member { Entity = entity, Chunk = chunk, Row = (int)location.Row });
    }
  }

  // Members of one archetype go to the same one, whose rows can only be reserved once.
  private void ReserveRows() {
    foreach (ref var member in Members) {
      member.Plan = transitions.Clone(member.Chunk.Archetype);
      member.DestinationIndex = FindDestination(member.Plan.Destination);
      ref var destination = ref CollectionsMarshal.AsSpan(_destinations)[member.DestinationIndex];
      destination.Rows = checked(destination.Rows + _copies);
    }

    foreach (ref var destination in CollectionsMarshal.AsSpan(_destinations)) {
      destination.Run = _reserved.Count;
      store.ReserveRows(destination.Archetype, destination.Rows, _reserved);
    }

    foreach (ref var member in Members) {
      ref var destination = ref CollectionsMarshal.AsSpan(_destinations)[member.DestinationIndex];
      member.FirstRun = destination.Run;
      member.Skipped = destination.Skipped;
      destination.Skipped += _copies;
      while (destination.Run < _reserved.Count &&
             destination.Skipped >= _reserved[destination.Run].Count) {
        destination.Skipped -= _reserved[destination.Run].Count;
        destination.Run++;
      }
    }
  }

  // A group has few archetypes.
  private int FindDestination(Archetype archetype) {
    for (var index = 0; index < _destinations.Count; index++)
      if (ReferenceEquals(_destinations[index].Archetype, archetype)) {
        return index;
      }

    _destinations.Add(new Destination { Archetype = archetype });
    return _destinations.Count - 1;
  }

  // Also finds out whether anything has to be mapped, because both look at every component.
  private unsafe void ReserveBuffers(ref readonly Member member) {
    var columns = member.Plan.Destination.Layout.Columns;
    for (var index = 0; index < columns.Length; index++) {
      var component = components.Resolve(columns[index].Id);
      _hasMappers |= component.References is not null;
      if (!component.IsBuffer) {
        continue;
      }

      var header = (BufferHeader*)member.AddressOf(member.Plan.Copies[index]);
      if (header->Length <= component.InlineCapacity) {
        continue;
      }

      var elements = AllElements(header, component.ElementSize);
      for (var copy = 0; copy < _copies; copy++) buffers.Add(elements);
    }
  }

  private void WriteEntities(ref readonly Member member) {
    foreach (var (chunk, first, count) in RunsOf(in member)) {
      foreach (ref var entity in chunk.EntitiesAt(first, count)) {
        var slot = entities.Reserve();
        entity = new Entity(worldId, slot.Index, slot.Generation);
        if (_hasMappers) {
          _handles.Add(entity);
        }
      }
    }
  }

  // The payload is not cleared between uses, so every column and every bit of the new rows is written.
  private unsafe void WriteComponents(ref readonly Member member, ref int block) {
    var columns = member.Plan.Destination.Layout.Columns;
    for (var index = 0; index < columns.Length; index++) {
      var column = member.Plan.Copies[index];
      var source = member.AddressOf(column);
      var component = components.Resolve(columns[index].Id);
      if (component.IsBuffer &&
          ((BufferHeader*)source)->Address != 0) {
        WriteBuffers(in member, column, in component, (BufferHeader*)source, ref block);
        continue;
      }

      var value = new ReadOnlySpan<byte>(source, column.Size);
      foreach (var rows in RunsOf(in member))
        CreationTemplate.Repeat(value,
          new Span<byte>(AddressOf(in rows, column, 0), checked(rows.Count * column.Size)));
    }

    foreach (var (from, to) in member.Plan.EnableCopies) {
      var isEnabled = member.Chunk.IsEnabled(from, member.Row);
      foreach (var rows in RunsOf(in member)) rows.Chunk.SetEnabled(to, rows.First, rows.Count, isEnabled);
    }
  }

  // The source has its elements outside the chunk. The copies have them in the row when they fit there, and otherwise in
  // the blocks that were reserved in this same order.
  private unsafe void WriteBuffers(ref readonly Member member, CopyOperation column, in RegisteredComponent component,
    BufferHeader* source, ref int block) {
    var elements = AllElements(source, component.ElementSize);
    var isInline = source->Length <= component.InlineCapacity;
    var header = new BufferHeader { Length = source->Length, OutsideCapacity = isInline ? 0 : source->Length };
    foreach (var rows in RunsOf(in member)) {
      var address = AddressOf(in rows, column, 0);
      for (var row = 0; row < rows.Count; row++) {
        if (isInline) {
          elements.CopyTo(new Span<byte>(address + BufferHeader.BYTES, elements.Length));
        }
        else {
          header.Address = buffers.AddressOf(block++);
        }

        *(BufferHeader*)address = header;
        address += column.Size;
      }
    }
  }

  // The copies of a value are equal, so when the first one has nothing to replace, neither do the others.
  private unsafe void MapReferences(ref readonly Member member) {
    var columns = member.Plan.Destination.Layout.Columns;
    for (var index = 0; index < columns.Length; index++) {
      var component = components.Resolve(columns[index].Id);
      if (component.References is null) {
        continue;
      }

      _isReplaced = false;
      var copy = 0;
      foreach (var rows in RunsOf(in member))
        for (var row = 0; row < rows.Count && (copy == 0 || _isReplaced); row++)
          MapRow(in component, AddressOf(in rows, member.Plan.Copies[index], row), copy++);
    }
  }

  private unsafe void MapRow(in RegisteredComponent component, byte* row, int copy)
    => component.References?.MapColumn(component.IsBuffer
      ? AllElements((BufferHeader*)row, component.ElementSize)
      : new Span<byte>(row, component.StorageSize), new EntityReferenceMap(this, copy));

  // Backwards, so that the ones reserved first are the first to be used again.
  private void CancelSlots() {
    for (var index = _reserved.Count - 1; index >= 0; index--) {
      var handles = _reserved[index].Chunk.EntitiesAt(_reserved[index].First, _reserved[index].Count);
      for (var row = handles.Length - 1; row >= 0; row--)
        entities.Cancel(new EntityReservation(handles[row].Index, handles[row].Generation));
    }

    _hasSlots = false;
  }

  private static unsafe Span<byte> AllElements(BufferHeader* header, int elementSize)
    => BufferMemory.LastElements(header, elementSize, checked(header->Length * elementSize));

  private static unsafe byte* AddressOf(in ChunkRows rows, CopyOperation column, int row)
    => (byte*)rows.Chunk.Payload.Address + column.DestinationOffset + (long)(rows.First + row) * column.Size;

  /// <summary>An entity that is cloned, where it is, and where its copies go.</summary>
  [StructLayout(LayoutKind.Auto)]
  private struct Member {
    internal Entity Entity { get; init; }
    internal ChunkDescriptor Chunk { get; init; }
    internal int Row { get; init; }
    internal TransitionPlan Plan { get; set; }
    internal int DestinationIndex { get; set; }

    /// <summary>The reserved run with its first copy, and how many rows of that run belong to other members.</summary>
    internal int FirstRun { get; set; }

    internal int Skipped { get; set; }

    internal readonly unsafe byte* AddressOf(CopyOperation column)
      => (byte*)Chunk.Payload.Address + column.SourceOffset + (long)Row * column.Size;
  }

  // Run and Skipped are the first reserved row that no member has yet.
  [StructLayout(LayoutKind.Auto)]
  private struct Destination {
    internal Archetype Archetype { get; init; }
    internal int Rows { get; set; }
    internal int Run { get; set; }
    internal int Skipped { get; set; }
  }

  /// <summary>The rows with the copies of one member, chunk by chunk, in the order of the copies.</summary>
  [StructLayout(LayoutKind.Auto)]
  private ref struct Runs(ReadOnlySpan<ChunkRows> reserved, int skipped, int remaining) {
    private readonly ReadOnlySpan<ChunkRows> _reserved = reserved;
    private int _next;
    private int _remaining = remaining;
    private int _skipped = skipped;

    public ChunkRows Current { get; private set; }

    public readonly Runs GetEnumerator()
      => this;

    public bool MoveNext() {
      if (_remaining == 0) {
        return false;
      }

      var (chunk, first, count) = _reserved[_next++];
      var taken = Math.Min(count - _skipped, _remaining);
      Current = new ChunkRows(chunk, first + _skipped, taken);
      _skipped = 0;
      _remaining -= taken;
      return true;
    }
  }
}

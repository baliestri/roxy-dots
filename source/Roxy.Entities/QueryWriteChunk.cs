// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Access;
using Roxy.Entities.Queries;
using Roxy.Entities.Storage;

namespace Roxy.Entities;

/// <summary>Authorized columns borrowed until the originating exclusive query acquisition ends.</summary>
public readonly ref struct QueryWriteChunk {
  private readonly QueryArchetypeBinding? _binding;
  private readonly ChunkDescriptor? _chunk;
  private readonly QueryPlan? _plan;
  private readonly AccessToken _token;

  internal QueryWriteChunk(World owner, QueryPlan plan, AccessToken token, QueryArchetypeBinding binding,
    ChunkDescriptor chunk, CommandBuffer? commands = null) {
    Owner = owner;
    _plan = plan;
    _token = token;
    _binding = binding;
    _chunk = chunk;
    // Absent for every traversal that was not given a buffer; the property says so when it is asked.
    Commands = commands!;
  }

  /// <summary>
  ///   The buffer the work of a parallel traversal records into for this chunk. It is not the buffer the
  ///   traversal was given: what is recorded here reaches that one when every chunk is done, in the order of the
  ///   chunks. A deferred entity it creates is only a target while this chunk is being worked on. Fails for a
  ///   traversal that was not given a buffer.
  /// </summary>
  public CommandBuffer Commands {
    get
    {
      Owner.ValidateQueryAccess(_plan!, _token, AccessKind.Write);
      return field ?? throw new InvalidOperationException(
        "This traversal has no command buffer; pass one to ForEachParallel to record commands from its chunks.");
    }
  }

  /// <summary>The number of rows, including those that <see cref="Matches" /> leaves out.</summary>
  public int Count {
    get
    {
      Owner.ValidateQueryAccess(_plan!, _token, AccessKind.Write);
      return _chunk!.Count;
    }
  }

  /// <summary>Borrows the entity of every row, in the same order as the component columns.</summary>
  public unsafe ReadOnlySpan<Entity> Entities {
    get
    {
      Owner.ValidateQueryAccess(_plan!, _token, AccessKind.Write);
      return new ReadOnlySpan<Entity>((byte*)_chunk!.Payload.Address + _chunk.Archetype.Layout.EntityOffset,
        _chunk.Count);
    }
  }

  /// <summary>Borrows a declared RO or RW column. Previously returned spans cannot be revoked after disposal.</summary>
  public unsafe ReadOnlySpan<T> Read<T>() where T : unmanaged, IComponent {
    var owner = Owner;
    owner.ValidateQueryAccess(_plan!, _token, AccessKind.Write);
    var component = owner.ResolveUnbuffered<T>();
    var column = _binding!.GetColumn(component.Id, QueryAccessMode.Read);
    return new ReadOnlySpan<T>((byte*)_chunk!.Payload.Address + column.Offset, _chunk.Count);
  }

  /// <summary>Borrows a declared RW column. The span must not be used after the acquisition ends.</summary>
  public Span<T> Write<T>() where T : unmanaged, IComponent {
    var owner = Owner;
    owner.ValidateQueryAccess(_plan!, _token, AccessKind.Write);
    var component = owner.ResolveUnbuffered<T>();
    return Borrow<T>(_binding!.GetColumn(component.Id, QueryAccessMode.Write));
  }

  /// <summary>Borrows a declared RO or RW column through a handle of this query.</summary>
  public unsafe ReadOnlySpan<T> Read<T>(QueryColumn<T> column) where T : unmanaged, IComponent {
    Owner.ValidateQueryAccess(_plan!, _token, AccessKind.Write);
    var layout = _binding!.GetColumn(_plan!, column.Plan, column.Slot, column.Mode, QueryAccessMode.Read);
    return new ReadOnlySpan<T>((byte*)_chunk!.Payload.Address + layout.Offset, _chunk.Count);
  }

  /// <summary>Borrows a declared RW column through a handle of this query.</summary>
  public Span<T> Write<T>(QueryColumn<T> column) where T : unmanaged, IComponent {
    Owner.ValidateQueryAccess(_plan!, _token, AccessKind.Write);
    return Borrow<T>(_binding!.GetColumn(_plan!, column.Plan, column.Slot, column.Mode, QueryAccessMode.Write));
  }

  /// <summary>Whether the entities of this chunk have <typeparamref name="T" />, declared by the query or not.</summary>
  public bool Has<T>() where T : unmanaged, IComponent {
    var owner = Owner;
    owner.ValidateQueryAccess(_plan!, _token, AccessKind.Write);
    return _chunk!.Archetype.Contains(owner.ResolveQueryComponent<T>().Id);
  }

  /// <summary>
  ///   Borrows a declared RO or RW column when this chunk has it. It returns false, with an empty span, for an
  ///   optional component the chunk does not have.
  /// </summary>
  public unsafe bool TryRead<T>(out ReadOnlySpan<T> values) where T : unmanaged, IComponent {
    var owner = Owner;
    owner.ValidateQueryAccess(_plan!, _token, AccessKind.Write);
    var component = owner.ResolveUnbuffered<T>();
    if (!_binding!.TryGetColumn(component.Id, QueryAccessMode.Read, out var column)) {
      values = default;
      return false;
    }

    values = new ReadOnlySpan<T>((byte*)_chunk!.Payload.Address + column.Offset, _chunk.Count);
    return true;
  }

  /// <summary>
  ///   Borrows a declared RW column when this chunk has it. It returns false, with an empty span, for an optional
  ///   component the chunk does not have.
  /// </summary>
  public bool TryWrite<T>(out Span<T> values) where T : unmanaged, IComponent {
    var owner = Owner;
    owner.ValidateQueryAccess(_plan!, _token, AccessKind.Write);
    var component = owner.ResolveUnbuffered<T>();
    if (!_binding!.TryGetColumn(component.Id, QueryAccessMode.Write, out var column)) {
      values = default;
      return false;
    }

    values = Borrow<T>(column);
    return true;
  }

  /// <summary>Like <see cref="TryRead{T}(out ReadOnlySpan{T})" />, through a handle of this query.</summary>
  public unsafe bool TryRead<T>(QueryColumn<T> column, out ReadOnlySpan<T> values) where T : unmanaged, IComponent {
    Owner.ValidateQueryAccess(_plan!, _token, AccessKind.Write);
    if (!_binding!.TryGetColumn(_plan!, column.Plan, column.Slot, column.Mode, QueryAccessMode.Read,
          out var layout)) {
      values = default;
      return false;
    }

    values = new ReadOnlySpan<T>((byte*)_chunk!.Payload.Address + layout.Offset, _chunk.Count);
    return true;
  }

  /// <summary>Like <see cref="TryWrite{T}(out Span{T})" />, through a handle of this query.</summary>
  public bool TryWrite<T>(QueryColumn<T> column, out Span<T> values) where T : unmanaged, IComponent {
    Owner.ValidateQueryAccess(_plan!, _token, AccessKind.Write);
    if (!_binding!.TryGetColumn(_plan!, column.Plan, column.Slot, column.Mode, QueryAccessMode.Write,
          out var layout)) {
      values = default;
      return false;
    }

    values = Borrow<T>(layout);
    return true;
  }

  /// <summary>
  ///   Hands out a declared lookup that reads <typeparamref name="T" /> of any entity. It is valid until the
  ///   acquisition ends.
  /// </summary>
  public ReadLookup<T> ReadLookup<T>() where T : unmanaged, IComponent {
    var owner = Owner;
    owner.ValidateQueryAccess(_plan!, _token, AccessKind.Write);
    var component = owner.ResolveUnbuffered<T>();
    return new ReadLookup<T>(owner, _token, _plan!.Definition.Lookups.Require(component.Id, QueryAccessMode.Read));
  }

  /// <summary>Like <see cref="ReadLookup{T}()" />, through a handle of this query.</summary>
  public ReadLookup<T> ReadLookup<T>(QueryLookup<T> lookup) where T : unmanaged, IComponent {
    var owner = Owner;
    owner.ValidateQueryAccess(_plan!, _token, AccessKind.Write);
    return new ReadLookup<T>(owner, _token, lookup.Require(_plan!, QueryAccessMode.Read));
  }

  /// <summary>
  ///   Hands out a declared lookup that writes <typeparamref name="T" /> of any entity. It is valid until the
  ///   acquisition ends.
  /// </summary>
  public WriteLookup<T> WriteLookup<T>() where T : unmanaged, IComponent {
    var owner = Owner;
    owner.ValidateQueryAccess(_plan!, _token, AccessKind.Write);
    var component = owner.ResolveUnbuffered<T>();
    return new WriteLookup<T>(owner, _token, _plan!.Definition.Lookups.Require(component.Id, QueryAccessMode.Write));
  }

  /// <summary>Like <see cref="WriteLookup{T}()" />, through a handle of this query.</summary>
  public WriteLookup<T> WriteLookup<T>(QueryLookup<T> lookup) where T : unmanaged, IComponent {
    var owner = Owner;
    owner.ValidateQueryAccess(_plan!, _token, AccessKind.Write);
    return new WriteLookup<T>(owner, _token, lookup.Require(_plan!, QueryAccessMode.Write));
  }

  /// <summary>
  ///   Borrows the declared buffers of <typeparamref name="T" />, one per row. They must not be used after the
  ///   acquisition ends.
  /// </summary>
  public ReadBuffers<T> ReadBuffers<T>() where T : unmanaged, IBufferElement {
    var owner = Owner;
    owner.ValidateQueryAccess(_plan!, _token, AccessKind.Write);
    return BorrowRead<T>(_binding!.GetColumn(owner.ResolveQueryComponent<T>().Id, QueryAccessMode.Read));
  }

  /// <summary>Like <see cref="ReadBuffers{T}()" />, through a handle of this query.</summary>
  public ReadBuffers<T> ReadBuffers<T>(QueryBuffers<T> buffers) where T : unmanaged, IBufferElement {
    Owner.ValidateQueryAccess(_plan!, _token, AccessKind.Write);
    return BorrowRead<T>(_binding!.GetColumn(_plan!, buffers.Plan, buffers.Slot, buffers.Mode, QueryAccessMode.Read));
  }

  /// <summary>
  ///   Borrows the declared buffers of <typeparamref name="T" /> for writing, one per row. Like
  ///   <see cref="Write{T}()" />, it counts as a change of the component in this chunk. They must not be used after the
  ///   acquisition ends.
  /// </summary>
  public WriteBuffers<T> WriteBuffers<T>() where T : unmanaged, IBufferElement {
    var owner = Owner;
    owner.ValidateQueryAccess(_plan!, _token, AccessKind.Write);
    var component = owner.ResolveQueryComponent<T>();
    return BorrowWrite<T>(_binding!.GetColumn(component.Id, QueryAccessMode.Write), component.InlineCapacity);
  }

  /// <summary>Like <see cref="WriteBuffers{T}()" />, through a handle of this query.</summary>
  public WriteBuffers<T> WriteBuffers<T>(QueryBuffers<T> buffers) where T : unmanaged, IBufferElement {
    Owner.ValidateQueryAccess(_plan!, _token, AccessKind.Write);
    return BorrowWrite<T>(
      _binding!.GetColumn(_plan!, buffers.Plan, buffers.Slot, buffers.Mode, QueryAccessMode.Write),
      buffers.InlineCapacity);
  }

  /// <summary>
  ///   Hands out a declared lookup that reads the buffer of any entity. It is valid until the acquisition ends.
  /// </summary>
  public ReadBufferLookup<T> ReadBufferLookup<T>() where T : unmanaged, IBufferElement {
    var owner = Owner;
    owner.ValidateQueryAccess(_plan!, _token, AccessKind.Write);
    var component = owner.ResolveQueryComponent<T>();
    return new ReadBufferLookup<T>(owner, _token,
      _plan!.Definition.Lookups.Require(component.Id, QueryAccessMode.Read));
  }

  /// <summary>Like <see cref="ReadBufferLookup{T}()" />, through a handle of this query.</summary>
  public ReadBufferLookup<T> ReadBufferLookup<T>(QueryBufferLookup<T> lookup) where T : unmanaged, IBufferElement {
    var owner = Owner;
    owner.ValidateQueryAccess(_plan!, _token, AccessKind.Write);
    return new ReadBufferLookup<T>(owner, _token, lookup.Require(_plan!, QueryAccessMode.Read));
  }

  /// <summary>
  ///   Hands out a declared lookup that writes the buffer of any entity. It is valid until the acquisition ends.
  /// </summary>
  public WriteBufferLookup<T> WriteBufferLookup<T>() where T : unmanaged, IBufferElement {
    var owner = Owner;
    owner.ValidateQueryAccess(_plan!, _token, AccessKind.Write);
    var component = owner.ResolveQueryComponent<T>();
    return new WriteBufferLookup<T>(owner, _token,
      _plan!.Definition.Lookups.Require(component.Id, QueryAccessMode.Write));
  }

  /// <summary>Like <see cref="WriteBufferLookup{T}()" />, through a handle of this query.</summary>
  public WriteBufferLookup<T> WriteBufferLookup<T>(QueryBufferLookup<T> lookup) where T : unmanaged, IBufferElement {
    var owner = Owner;
    owner.ValidateQueryAccess(_plan!, _token, AccessKind.Write);
    return new WriteBufferLookup<T>(owner, _token, lookup.Require(_plan!, QueryAccessMode.Write));
  }

  /// <summary>
  ///   Whether the query selects a row of this chunk. Spans include every row; a row is left out when a required
  ///   component that can be disabled is disabled in it, or an excluded one is enabled. Always true for a query
  ///   without such components.
  /// </summary>
  public bool Matches(int row) {
    Owner.ValidateQueryAccess(_plan!, _token, AccessKind.Write);
    ArgumentOutOfRangeException.ThrowIfNegative(row);
    ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, _chunk!.Count);
    return _binding!.Matches(_chunk, row);
  }

  /// <summary>
  ///   Whether <typeparamref name="T" /> is enabled in a row. False when the entities of this chunk lack it, which
  ///   is what an optional component needs to know.
  /// </summary>
  public bool IsEnabled<T>(int row) where T : unmanaged, IEnableableComponent {
    var owner = Owner;
    owner.ValidateQueryAccess(_plan!, _token, AccessKind.Write);
    ArgumentOutOfRangeException.ThrowIfNegative(row);
    ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, _chunk!.Count);
    return _chunk.Archetype.Layout.TryGetEnableColumn(owner.ResolveQueryComponent<T>().Id, out var column) &&
           _chunk.IsEnabled(column, row);
  }

  /// <summary>
  ///   The rows of this chunk the query selects, validated once. In a loop over the rows, take this once per chunk
  ///   instead of calling <see cref="Matches" /> for every row.
  /// </summary>
  public QueryRows SelectedRows() {
    Owner.ValidateQueryAccess(_plan!, _token, AccessKind.Write);
    return _binding!.SelectRows(_chunk!);
  }

  /// <summary>
  ///   The rows of this chunk in which <typeparamref name="T" /> is enabled, validated once; none when the entities
  ///   of this chunk lack it. The per-chunk form of <see cref="IsEnabled{T}" />.
  /// </summary>
  public unsafe QueryRows EnabledRows<T>() where T : unmanaged, IEnableableComponent {
    var owner = Owner;
    owner.ValidateQueryAccess(_plan!, _token, AccessKind.Write);
    return _chunk!.Archetype.Layout.TryGetEnableColumn(owner.ResolveQueryComponent<T>().Id, out var column)
      ? QueryRows.Bits(_chunk.Count, (byte*)_chunk.Payload.Address + column.Offset)
      : QueryRows.None(_chunk.Count);
  }

  // Handing out a mutable span counts as a change of the column in this chunk, whether or not anything is written:
  // the runtime does not compare values. It is one store per borrowed span, never one per row.
  private unsafe Span<T> Borrow<T>(ColumnLayout column) where T : unmanaged, IComponent {
    _chunk!.Stamp(column, Owner.VersionOf(_token));
    return new Span<T>((byte*)_chunk.Payload.Address + column.Offset, _chunk.Count);
  }

  private ReadBuffers<T> BorrowRead<T>(ColumnLayout column) where T : unmanaged, IBufferElement
    => new(_chunk!.Payload.Address + column.Offset, column.ElementSize, _chunk.Count);

  private WriteBuffers<T> BorrowWrite<T>(ColumnLayout column, int inlineCapacity) where T : unmanaged, IBufferElement {
    _chunk!.Stamp(column, Owner.VersionOf(_token));
    return new WriteBuffers<T>(Owner, _token, _chunk.Payload.Address + column.Offset, column.ElementSize,
      inlineCapacity, _chunk.Count);
  }

  private World Owner => field ?? throw new InvalidOperationException("Chunk has no owning World.");
}

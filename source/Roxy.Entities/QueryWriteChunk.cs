// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under zlib license.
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
    ChunkDescriptor chunk) {
    Owner = owner;
    _plan = plan;
    _token = token;
    _binding = binding;
    _chunk = chunk;
  }

  public int Count {
    get
    {
      Owner.ValidateQueryAccess(_plan!, _token, AccessKind.Write);
      return _chunk!.Count;
    }
  }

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
    var component = owner.ResolveQueryComponent<T>();
    var column = _binding!.GetColumn(component.Id, QueryAccessMode.Read);
    return new ReadOnlySpan<T>((byte*)_chunk!.Payload.Address + column.Offset, _chunk.Count);
  }

  /// <summary>Borrows a declared RW column. The span must not be used after the acquisition ends.</summary>
  public unsafe Span<T> Write<T>() where T : unmanaged, IComponent {
    var owner = Owner;
    owner.ValidateQueryAccess(_plan!, _token, AccessKind.Write);
    var component = owner.ResolveQueryComponent<T>();
    var column = _binding!.GetColumn(component.Id, QueryAccessMode.Write);
    return new Span<T>((byte*)_chunk!.Payload.Address + column.Offset, _chunk.Count);
  }

  /// <summary>Borrows a declared RO or RW column through a handle of this query.</summary>
  public unsafe ReadOnlySpan<T> Read<T>(QueryColumn<T> column) where T : unmanaged, IComponent {
    Owner.ValidateQueryAccess(_plan!, _token, AccessKind.Write);
    var layout = _binding!.GetColumn(_plan!, column.Plan, column.Slot, column.Mode, QueryAccessMode.Read);
    return new ReadOnlySpan<T>((byte*)_chunk!.Payload.Address + layout.Offset, _chunk.Count);
  }

  /// <summary>Borrows a declared RW column through a handle of this query.</summary>
  public unsafe Span<T> Write<T>(QueryColumn<T> column) where T : unmanaged, IComponent {
    Owner.ValidateQueryAccess(_plan!, _token, AccessKind.Write);
    var layout = _binding!.GetColumn(_plan!, column.Plan, column.Slot, column.Mode, QueryAccessMode.Write);
    return new Span<T>((byte*)_chunk!.Payload.Address + layout.Offset, _chunk.Count);
  }

  private World Owner => field ?? throw new InvalidOperationException("Chunk has no owning World.");
}

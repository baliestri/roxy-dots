// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under zlib license.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Access;
using Roxy.Entities.Queries;
using Roxy.Entities.Storage;

namespace Roxy.Entities;

/// <summary>Read-only columns borrowed until the originating query acquisition ends.</summary>
public readonly ref struct QueryReadChunk {
  private readonly QueryArchetypeBinding? _binding;
  private readonly ChunkDescriptor? _chunk;
  private readonly QueryPlan? _plan;
  private readonly AccessToken _token;

  internal QueryReadChunk(World owner, QueryPlan plan, AccessToken token, QueryArchetypeBinding binding,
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
      Owner.ValidateQueryAccess(_plan!, _token, AccessKind.Read);
      return _chunk!.Count;
    }
  }

  public unsafe ReadOnlySpan<Entity> Entities {
    get
    {
      Owner.ValidateQueryAccess(_plan!, _token, AccessKind.Read);
      return new ReadOnlySpan<Entity>((byte*)_chunk!.Payload.Address + _chunk.Archetype.Layout.EntityOffset,
        _chunk.Count);
    }
  }

  /// <summary>Borrows an authorized column. Previously returned spans cannot be revoked after disposal.</summary>
  public unsafe ReadOnlySpan<T> Read<T>() where T : unmanaged, IComponent {
    var owner = Owner;
    owner.ValidateQueryAccess(_plan!, _token, AccessKind.Read);
    var component = owner.ResolveQueryComponent<T>();
    var column = _binding!.GetColumn(component.Id, QueryAccessMode.Read);
    return new ReadOnlySpan<T>((byte*)_chunk!.Payload.Address + column.Offset, _chunk.Count);
  }

  /// <summary>Borrows a column through a handle of this query, without a per-chunk type lookup.</summary>
  public unsafe ReadOnlySpan<T> Read<T>(QueryColumn<T> column) where T : unmanaged, IComponent {
    Owner.ValidateQueryAccess(_plan!, _token, AccessKind.Read);
    var layout = _binding!.GetColumn(_plan!, column.Plan, column.Slot, column.Mode, QueryAccessMode.Read);
    return new ReadOnlySpan<T>((byte*)_chunk!.Payload.Address + layout.Offset, _chunk.Count);
  }

  private World Owner => field ?? throw new InvalidOperationException("Chunk has no owning World.");
}

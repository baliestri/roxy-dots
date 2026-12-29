// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Access;
using Roxy.Entities.Storage;

namespace Roxy.Entities;

/// <summary>
///   The entities of one <see cref="EntityBlueprint.CreateMany" /> that share a chunk, borrowed until its scope ends.
///   Older entities of the same chunk are not shown.
/// </summary>
public readonly ref struct BlueprintChunk {
  private readonly World? _owner;
  private readonly ChunkRows _rows;
  private readonly CreationTemplate? _template;
  private readonly AccessToken _token;

  internal BlueprintChunk(World owner, CreationTemplate template, AccessToken token, ChunkRows rows) {
    _owner = owner;
    _template = template;
    _token = token;
    _rows = rows;
  }

  /// <summary>The number of new entities in this chunk.</summary>
  public int Count {
    get
    {
      Validate();
      return _rows.Count;
    }
  }

  /// <summary>Borrows the new entities, in the same order as the rows of every column.</summary>
  public unsafe ReadOnlySpan<Entity> Entities {
    get
    {
      Validate();
      var chunk = _rows.Chunk;
      return new ReadOnlySpan<Entity>((Entity*)(chunk.Payload.Address + chunk.Archetype.Layout.EntityOffset) +
                                      _rows.First, _rows.Count);
    }
  }

  /// <summary>
  ///   Borrows the values of <typeparamref name="T" />, which start as the default of the blueprint. Fails for a tag
  ///   and for a component outside the blueprint. The span must not be used after the scope ends.
  /// </summary>
  public unsafe Span<T> Write<T>() where T : unmanaged, IComponent {
    // No version is stamped: creating the entities under this same access already did.
    var component = Validate().ResolveQueryComponent<T>();
    var column = _template!.RequireColumn(component);
    return new Span<T>((void*)_rows.Chunk.AddressOf(column, _rows.First), _rows.Count);
  }

  /// <summary>
  ///   Borrows the buffers of <typeparamref name="T" />, which start with the elements of the blueprint. Fails for a
  ///   component outside the blueprint. They must not be used after the scope ends.
  /// </summary>
  public WriteBuffers<T> WriteBuffers<T>() where T : unmanaged, IBufferElement {
    var owner = Validate();
    var component = owner.ResolveQueryComponent<T>();
    var column = _template!.RequireBufferColumn(component);
    return new WriteBuffers<T>(owner, _token, _rows.Chunk.AddressOf(column, _rows.First), column.ElementSize,
      component.InlineCapacity, _rows.Count);
  }

  private World Validate() {
    var owner = _owner ?? throw new InvalidOperationException("Chunk has no owning World.");
    owner.ValidateCreation(_token);
    return owner;
  }
}

// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.InteropServices;
using Roxy.Entities.Resources;
using Roxy.Entities.Serialization;

namespace Roxy.Entities.Registration;

internal sealed class TypedEntityReferenceMapping<T>(EntityReferenceMapper<T> first) : EntityReferenceMapping
  where T : unmanaged {
  private EntityReferenceMapper<T> _mapper = first;

  /// <summary>Adds a mapper that runs after the ones already present.</summary>
  internal void Add(EntityReferenceMapper<T> mapper)
    => _mapper += mapper;

  internal override void MapColumn(Span<byte> column, EntityReferenceMap map) {
    foreach (ref var value in MemoryMarshal.Cast<byte, T>(column)) _mapper(ref value, map);
  }

  internal override void MapResource(ResourceStore store, EntityReferenceMap map)
    => _mapper(ref store.Get<T>(), map);
}

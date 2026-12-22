// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Resources;
using Roxy.Entities.Serialization;

namespace Roxy.Entities.Registration;

/// <summary>Applies the mappers of one type without the caller knowing the type.</summary>
internal abstract class EntityReferenceMapping {
  internal abstract void MapColumn(Span<byte> column, EntityReferenceMap map);

  internal abstract void MapResource(ResourceStore store, EntityReferenceMap map);
}

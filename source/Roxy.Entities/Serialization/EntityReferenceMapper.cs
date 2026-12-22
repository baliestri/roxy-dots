// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.Serialization;

/// <summary>
///   Replaces every <see cref="Entity" /> held by <paramref name="value" /> with the result of
///   <see cref="EntityReferenceMap.Map" />. It runs once for each restored component value or resource.
/// </summary>
public delegate void EntityReferenceMapper<T>(ref T value, EntityReferenceMap map) where T : unmanaged;

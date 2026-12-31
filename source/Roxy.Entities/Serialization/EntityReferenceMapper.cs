// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.Serialization;

/// <summary>
///   Replaces every <see cref="Entity" /> held by <paramref name="value" /> with the result of
///   <see cref="EntityReferenceMap.Map" />, and does nothing else. It runs once for each restored component value or
///   resource. In a command buffer it runs on a copy of a recorded value that may hold a
///   <see cref="CommandBuffer.Reference" />, and again when playback has stored one that does. In
///   <see cref="World.Clone" /> it runs on the links of the entities that are cloned, and then on the values of the
///   copies.
/// </summary>
/// <remarks>
///   Parallel systems record from several threads, so it can run on more than one at the same time and must not depend on
///   state that changes.
/// </remarks>
public delegate void EntityReferenceMapper<T>(ref T value, EntityReferenceMap map) where T : unmanaged;

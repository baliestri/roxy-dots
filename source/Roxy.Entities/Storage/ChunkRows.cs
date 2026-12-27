// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.InteropServices;

namespace Roxy.Entities.Storage;

/// <summary>Consecutive rows of one chunk.</summary>
[StructLayout(LayoutKind.Auto)]
internal readonly record struct ChunkRows(ChunkDescriptor Chunk, int First, int Count);

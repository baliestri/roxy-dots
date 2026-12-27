// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Roxy.Entities.Storage;

/// <summary>The row an entity was just created in, while the access that created it is held.</summary>
[StructLayout(LayoutKind.Auto)]
internal readonly record struct CreatedRow(Entity Entity, ChunkDescriptor Chunk, int Row) {
  internal unsafe void Write<T>(ColumnLayout column, in T value) where T : unmanaged, IComponent
    => Unsafe.Write((void*)Chunk.AddressOf(column, Row), value);
}

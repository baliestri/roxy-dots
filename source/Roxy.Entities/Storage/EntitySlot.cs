// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.InteropServices;

namespace Roxy.Entities.Storage;

[StructLayout(LayoutKind.Sequential)]
internal struct EntitySlot {
  public uint Generation;
  public uint ChunkId;
  public uint Row;
  public uint NextFree;
}

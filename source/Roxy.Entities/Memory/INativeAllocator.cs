// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under zlib license.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.Memory;

internal interface INativeAllocator {
  nint Allocate(nuint bytes, nuint alignment);

  void Free(nint address);
}

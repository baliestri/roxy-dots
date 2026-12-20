// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.Registration;

internal static class ResourceKey<T> where T : unmanaged {
  internal readonly static object Value = new();
}

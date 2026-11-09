// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under zlib license.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.Registration;

internal static class ComponentKey<T> where T : unmanaged, IComponent {
  internal readonly static object Value = new();
}

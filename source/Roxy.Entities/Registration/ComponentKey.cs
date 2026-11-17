// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;

namespace Roxy.Entities.Registration;

[SuppressMessage("ReSharper", "UnusedTypeParameter",
  Justification = "Each closed generic type owns a distinct registration key even though T is not stored in a field.")]
[SuppressMessage("ReSharper", "StaticMemberInGenericType",
  Justification = "One static key per closed component type is intentional; numeric IDs remain registry-local.")]
internal static class ComponentKey<T> where T : unmanaged, IComponent {
  internal readonly static object Value = new();
}

// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.InteropServices;
using Roxy.Entities.Registration;

namespace Roxy.Entities.Queries;

[StructLayout(LayoutKind.Sequential)]
internal readonly record struct QueryAccessEntry(ComponentTypeId Id, QueryAccessMode Mode) {
  /// <summary>
  ///   An optional entry authorizes access without requiring the component, so it takes no part in the selection
  ///   and its column may be absent from a matching archetype.
  /// </summary>
  internal bool Optional { get; init; }
}

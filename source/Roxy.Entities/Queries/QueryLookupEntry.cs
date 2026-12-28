// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.InteropServices;
using Roxy.Entities.Registration;

namespace Roxy.Entities.Queries;

/// <summary>
///   Access a query declares to a component of any entity, not only of the rows it selects. It carries what a lookup
///   asks about the component for every entity, so finding one never searches for its registration.
/// </summary>
[StructLayout(LayoutKind.Auto)]
internal readonly record struct QueryLookupEntry(ComponentTypeId Id, QueryAccessMode Mode) {
  internal bool IsTag { get; init; }

  internal bool IsEnableable { get; init; }
}

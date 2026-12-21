// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.InteropServices;
using Roxy.Entities.Registration;
using Roxy.Entities.Storage;

namespace Roxy.Entities.Queries;

[StructLayout(LayoutKind.Sequential)]
internal readonly record struct QueryColumnBinding(ComponentTypeId Id, QueryAccessMode Mode, ColumnLayout Column) {
  /// <summary>False only for an optional entry whose component the archetype does not have.</summary>
  internal bool Present { get; init; } = true;
}

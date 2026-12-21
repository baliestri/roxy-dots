// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using Roxy.Entities.Queries;

namespace Roxy.Entities;

/// <summary>
///   A typed column of one prepared query, resolved once so chunk access needs no type lookup. It is only valid with
///   chunks of the query that created it and does not extend any borrow lifetime.
/// </summary>
[StructLayout(LayoutKind.Auto)]
[SuppressMessage("ReSharper", "UnusedTypeParameter",
  Justification = "The type parameter ties the handle to its component so chunk access returns correctly typed spans.")]
public readonly struct QueryColumn<T> where T : unmanaged, IComponent {
  internal QueryColumn(QueryPlan plan, int slot, QueryAccessMode mode) {
    Plan = plan;
    Slot = slot;
    Mode = mode;
  }

  internal QueryPlan? Plan { get; }

  internal int Slot { get; }

  internal QueryAccessMode Mode { get; }
}

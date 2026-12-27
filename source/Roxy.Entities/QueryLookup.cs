// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using Roxy.Entities.Queries;

namespace Roxy.Entities;

/// <summary>
///   A lookup of one prepared query, resolved once so chunks can hand it out without a type lookup. Only the query
///   that created the handle accepts it.
/// </summary>
[StructLayout(LayoutKind.Auto)]
[SuppressMessage("ReSharper", "UnusedTypeParameter",
  Justification = "The type parameter ties the handle to its component so chunks return correctly typed lookups.")]
public readonly struct QueryLookup<T> where T : unmanaged, IComponent {
  private readonly QueryLookupEntry _entry;
  private readonly QueryPlan? _plan;

  internal QueryLookup(QueryPlan plan, QueryLookupEntry entry) {
    _plan = plan;
    _entry = entry;
  }

  internal QueryLookupEntry Require(QueryPlan plan, QueryAccessMode required)
    => ReferenceEquals(plan, _plan)
      ? QueryLookups.Authorize(_entry, required)
      : throw new InvalidOperationException("Lookup handle does not belong to this query.");
}

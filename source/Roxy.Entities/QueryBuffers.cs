// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using Roxy.Entities.Queries;

namespace Roxy.Entities;

/// <summary>
///   The buffers a prepared query declares, resolved once so chunk access needs no type lookup. Only the query that
///   created the handle accepts it.
/// </summary>
[StructLayout(LayoutKind.Auto)]
[SuppressMessage("ReSharper", "UnusedTypeParameter",
  Justification = "The type parameter ties the handle to its element so chunks return correctly typed buffers.")]
public readonly struct QueryBuffers<T> where T : unmanaged, IBufferElement {
  internal QueryBuffers(QueryPlan plan, int slot, QueryAccessMode mode, int inlineCapacity) {
    Plan = plan;
    Slot = slot;
    Mode = mode;
    InlineCapacity = inlineCapacity;
  }

  internal QueryPlan? Plan { get; }

  internal int Slot { get; }

  internal QueryAccessMode Mode { get; }

  internal int InlineCapacity { get; }
}

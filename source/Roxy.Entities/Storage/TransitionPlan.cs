// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under zlib license.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.Storage;

internal sealed class TransitionPlan {
  private readonly CopyOperation[] _copies;

  internal TransitionPlan(Archetype destination, ReadOnlySpan<CopyOperation> copies) {
    Destination = destination;
    _copies = copies.ToArray();
  }

  internal Archetype Destination { get; }
  internal ReadOnlySpan<CopyOperation> Copies => _copies;
}

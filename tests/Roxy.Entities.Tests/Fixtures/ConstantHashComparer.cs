// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Storage;

namespace Roxy.Entities.Tests.Fixtures;

internal sealed class ConstantHashComparer : IEqualityComparer<ArchetypeSignature> {
  public bool Equals(ArchetypeSignature? x, ArchetypeSignature? y)
    => ReferenceEquals(x, y) || x is not null && x.Equals(y);

  public int GetHashCode(ArchetypeSignature obj)
    => 1;
}

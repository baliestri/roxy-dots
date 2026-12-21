// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.Identity;

internal sealed class WorldIdIssuer {
  private readonly Lock _gate = new();
  private ulong _lastIssued;

  internal WorldIdIssuer(ulong lastIssued = 0)
    => _lastIssued = lastIssued;

  internal static WorldIdIssuer Shared { get; } = new();

  internal ulong Next() {
    lock (_gate) {
      if (_lastIssued == ulong.MaxValue) {
        throw new InvalidOperationException("WorldId space exhausted.");
      }

      return ++_lastIssued;
    }
  }
}

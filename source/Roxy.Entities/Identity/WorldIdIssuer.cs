// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;

namespace Roxy.Entities.Identity;

internal sealed class WorldIdIssuer {
  // The ids above it are for the handles CommandBuffer.Reference gives out.
  private const ulong LAST = long.MaxValue;

  // A plain monitor, not a Lock: .NET 8 has no Lock, and a monitor allocates nothing when a thread blocks on it.
  [SuppressMessage("Performance", "MA0158:Use System.Threading.Lock",
    Justification = "Lock does not exist on net8.0; one gate type serves every target.")]
  [SuppressMessage("ReSharper", "ChangeFieldTypeToSystemThreadingLock",
    Justification = "Lock does not exist on net8.0; one gate type serves every target.")]
  private readonly object _gate = new();

  private ulong _lastIssued;

  internal WorldIdIssuer(ulong lastIssued = 0)
    => _lastIssued = lastIssued;

  internal static WorldIdIssuer Shared { get; } = new();

  internal ulong Next() {
    lock (_gate) {
      if (_lastIssued >= LAST) {
        throw new InvalidOperationException("WorldId space exhausted.");
      }

      return ++_lastIssued;
    }
  }
}

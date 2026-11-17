// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.InteropServices;

namespace Roxy.Entities.Access;

[StructLayout(LayoutKind.Sequential)]
internal readonly record struct AccessToken(int Slot, ulong Generation) {
  /// <summary>
  ///   The change version of this acquisition: the one it advanced the World to if it can write, the current one
  ///   otherwise. What it writes is stamped with it, and a query remembers it, so neither depends on what other
  ///   acquisitions did to the World's version meanwhile.
  /// </summary>
  internal ulong Version { get; init; }
}

// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.InteropServices;

namespace Roxy.Entities.Registration;

/// <summary>
///   What an older name was declared to be: <paramref name="Current" /> itself when it was renamed, or a value to
///   convert into it.
/// </summary>
[StructLayout(LayoutKind.Auto)]
internal readonly record struct FormerType(
  Type Current,
  ValueConversion? Conversion,
  ulong LayoutHash,
  bool WithoutHash) {
  /// <summary>Whether both describe the same bytes becoming the same type in the same way.</summary>
  internal bool IsSameAs(in FormerType other)
    => Current == other.Current && Conversion?.SourceType == other.Conversion?.SourceType &&
       LayoutHash == other.LayoutHash && WithoutHash == other.WithoutHash;
}

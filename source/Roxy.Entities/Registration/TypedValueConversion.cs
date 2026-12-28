// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Roxy.Entities.Serialization;

namespace Roxy.Entities.Registration;

internal sealed class TypedValueConversion<TOld, TCurrent> : ValueConversion
  where TOld : unmanaged, IMigratesTo<TCurrent> where TCurrent : unmanaged {
  internal override Type SourceType => typeof(TOld);

  internal override int SourceSize => Unsafe.SizeOf<TOld>();

  internal override void Convert(ReadOnlySpan<byte> source, Span<byte> destination) {
    while (!source.IsEmpty) {
      var old = MemoryMarshal.Read<TOld>(source);
      var current = old.Migrate();
      MemoryMarshal.Write(destination, in current);
      source = source[Unsafe.SizeOf<TOld>()..];
      destination = destination[Unsafe.SizeOf<TCurrent>()..];
    }
  }
}

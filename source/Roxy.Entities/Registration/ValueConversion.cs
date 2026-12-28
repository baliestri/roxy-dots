// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.Registration;

/// <summary>Converts values of an older version of a type, from the bytes of a snapshot.</summary>
internal abstract class ValueConversion {
  internal abstract Type SourceType { get; }

  internal abstract int SourceSize { get; }

  /// <summary>
  ///   Converts consecutive values from <paramref name="source" /> into <paramref name="destination" />, which has room
  ///   for as many current ones. Neither has to be aligned.
  /// </summary>
  internal abstract void Convert(ReadOnlySpan<byte> source, Span<byte> destination);
}

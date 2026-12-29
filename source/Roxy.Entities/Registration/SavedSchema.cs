// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Globalization;
using System.Runtime.InteropServices;

namespace Roxy.Entities.Registration;

/// <summary>What a snapshot says about one component or resource. The size of a buffer is the one of an element.</summary>
[StructLayout(LayoutKind.Auto)]
internal readonly record struct SavedSchema(string Name, int Size, ulong LayoutHash) {
  internal bool IsTag { get; init; }

  internal bool IsEnableable { get; init; }

  internal bool IsBuffer { get; init; }

  /// <summary>Whether the bytes of <paramref name="type" /> can be these, as far as both sides know their layout.</summary>
  internal bool Matches<T>(in T type) where T : struct, IRegisteredType
    => type.SavedSize == Size && type.IsTag == IsTag && type.IsBuffer == IsBuffer &&
       type.IsEnableable == IsEnableable && AgreesWith(type.LayoutHash);

  /// <summary>Zero on either side means the hash is unknown there, which agrees with any other.</summary>
  internal bool AgreesWith(ulong layoutHash)
    => LayoutHash == 0 || layoutHash == 0 || LayoutHash == layoutHash;

  /// <summary>Describes what was saved, for the errors.</summary>
  internal string Describe() {
    var shape = IsTag
      ? "a tag"
      : string.Create(CultureInfo.InvariantCulture,
        $"{(IsBuffer ? "a buffer with elements of " : "")}{Size} bytes and {(LayoutHash == 0 ? "no layout hash" : $"layout hash 0x{LayoutHash:X16}")}");
    return IsEnableable ? shape + ", and can be disabled" : shape;
  }
}

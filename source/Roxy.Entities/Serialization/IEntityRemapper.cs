// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.Serialization;

/// <summary>
///   Patches embedded <see cref="Entity" /> fields inside component columns or resources when restoring a snapshot
///   into a <see cref="World" /> with a different <see cref="World.Id" />.
/// </summary>
public interface IEntityRemapper {
  /// <summary>
  ///   Patches <paramref name="count" /> contiguous component values of <paramref name="stride" /> bytes each for the
  ///   component registered under <paramref name="displayName" />. For a buffer, it is called once for each one that is
  ///   not empty, and the values are its elements.
  /// </summary>
  void RemapComponent(string displayName, Span<byte> rawData, int count, int stride, ulong sourceWorldId,
    ulong targetWorldId);

  /// <summary>
  ///   Patches the raw bytes of the resource registered under <paramref name="displayName" /> before it is stored in
  ///   the target <see cref="World" />.
  /// </summary>
  void RemapResource(string displayName, Span<byte> rawData, ulong sourceWorldId, ulong targetWorldId);
}

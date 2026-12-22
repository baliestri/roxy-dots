// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.InteropServices;

namespace Roxy.Entities.Serialization;

/// <summary>Translates handles saved from one <see cref="World" /> into handles of the World being restored.</summary>
[StructLayout(LayoutKind.Auto)]
public readonly struct EntityReferenceMap {
  private readonly ulong _sourceWorldId;
  private readonly ulong _targetWorldId;

  internal EntityReferenceMap(ulong sourceWorldId, ulong targetWorldId) {
    _sourceWorldId = sourceWorldId;
    _targetWorldId = targetWorldId;
  }

  /// <summary>
  ///   Returns <paramref name="entity" /> as a handle of the target World when it names the source World, with the
  ///   same index and generation. Any other handle, <c>default</c> included, is returned unchanged.
  /// </summary>
  public Entity Map(Entity entity)
    => entity.WorldId == _sourceWorldId ? new Entity(_targetWorldId, entity.Index, entity.Generation) : entity;
}

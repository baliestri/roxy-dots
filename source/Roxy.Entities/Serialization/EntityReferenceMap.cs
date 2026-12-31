// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.InteropServices;

namespace Roxy.Entities.Serialization;

/// <summary>
///   Translates the handles inside a value: the ones saved from one <see cref="World" /> into handles of the World being
///   restored, or the ones <see cref="CommandBuffer.Reference" /> gave out into the entities that playback created.
/// </summary>
[StructLayout(LayoutKind.Auto)]
public readonly struct EntityReferenceMap {
  // When set, the handles are references of a command buffer, and the ids are not used.
  private readonly CommandBuffer? _commands;
  private readonly int _shift;
  private readonly ulong _sourceWorldId;
  private readonly ulong _targetWorldId;

  internal EntityReferenceMap(ulong sourceWorldId, ulong targetWorldId) {
    _sourceWorldId = sourceWorldId;
    _targetWorldId = targetWorldId;
  }

  internal EntityReferenceMap(CommandBuffer commands, int shift) {
    _commands = commands;
    _shift = shift;
  }

  /// <summary>
  ///   Returns what <paramref name="entity" /> has to be replaced with. In a restore, a handle of the source World
  ///   becomes one of the target World, with the same index and generation. In a command buffer, a reference to a
  ///   deferred entity becomes the entity that was created; while the value is still being recorded it is only checked,
  ///   on a copy, which throws <see cref="InvalidOperationException" /> when the buffer cannot use it. Any other handle,
  ///   <c>default</c> included, is returned unchanged.
  /// </summary>
  public Entity Map(Entity entity) {
    if (_commands is not null) {
      return CommandBuffer.IsReference(entity) ? _commands.MapReference(entity, _shift) : entity;
    }

    return entity.WorldId == _sourceWorldId ? new Entity(_targetWorldId, entity.Index, entity.Generation) : entity;
  }
}

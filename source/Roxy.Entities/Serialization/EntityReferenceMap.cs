// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.InteropServices;
using Roxy.Entities.Storage;

namespace Roxy.Entities.Serialization;

/// <summary>
///   Translates the handles inside a value: the ones saved from one <see cref="World" /> into handles of the World being
///   restored, the ones <see cref="CommandBuffer.Reference" /> gave out into the entities that playback created, or the
///   ones that <see cref="World.Clone" /> finds in a copy into the copies of the entities they name.
/// </summary>
[StructLayout(LayoutKind.Auto)]
public readonly struct EntityReferenceMap {
  // What translates the handles. Without either, they are those of a snapshot. This runs for every handle, so the struct
  // is kept small, and the two are apart instead of finding out the type of one.
  private readonly CommandBuffer? _commands;
  private readonly ClonedRows? _rows;
  private readonly ulong _sourceWorldId;

  // The id of the target World, what to add to the position of a reference of a command buffer, or the number of a copy.
  private readonly ulong _target;

  internal EntityReferenceMap(ulong sourceWorldId, ulong targetWorldId) {
    _sourceWorldId = sourceWorldId;
    _target = targetWorldId;
  }

  internal EntityReferenceMap(CommandBuffer commands, int shift) {
    _commands = commands;
    _target = unchecked((ulong)shift);
  }

  internal EntityReferenceMap(ClonedRows rows, int copy) {
    _rows = rows;
    _target = unchecked((ulong)copy);
  }

  /// <summary>
  ///   Returns what <paramref name="entity" /> has to be replaced with. In a restore, a handle of the source World
  ///   becomes one of the target World, with the same index and generation. In a command buffer, a reference to a
  ///   deferred entity becomes the entity that was created; while the value is still being recorded it is only checked,
  ///   on a copy, which throws <see cref="InvalidOperationException" /> when the buffer cannot use it. In a clone, a handle
  ///   of an entity that is cloned too becomes its copy. Any other handle, <c>default</c> included, is returned unchanged.
  /// </summary>
  public Entity Map(Entity entity) {
    if (_commands is not null) {
      return CommandBuffer.IsReference(entity) ? _commands.MapReference(entity, unchecked((int)_target)) : entity;
    }

    if (_rows is not null) {
      return _rows.Map(entity, unchecked((int)_target));
    }

    return entity.WorldId == _sourceWorldId ? new Entity(_target, entity.Index, entity.Generation) : entity;
  }
}

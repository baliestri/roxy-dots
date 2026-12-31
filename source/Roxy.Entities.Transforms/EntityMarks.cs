// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.Transforms;

/// <summary>
///   A small number per entity, zero until it is set. Clearing costs nothing: the marks of each use are above the ones of
///   the use before. They are found by index alone, so only entities that exist can be marked.
/// </summary>
internal sealed class EntityMarks {
  /// <summary>The largest mark.</summary>
  private const uint MAXIMUM = 7;

  private uint _floor;
  private uint[] _marks = [];

  internal uint this[Entity entity] {
    get => entity.Index < (uint)_marks.Length && _marks[entity.Index] > _floor ? _marks[entity.Index] - _floor : 0;
    set
    {
      if (entity.Index >= (uint)_marks.Length) {
        Array.Resize(ref _marks, (int)Math.Max(entity.Index + 1, Math.Min((uint)_marks.Length * 2, Array.MaxLength)));
      }

      _marks[entity.Index] = _floor + value;
    }
  }

  internal void Clear() {
    if (_floor > uint.MaxValue - 2 * MAXIMUM) {
      Array.Clear(_marks);
      _floor = 0;
      return;
    }

    _floor += MAXIMUM;
  }

  /// <summary>Marks an entity, and returns whether it had another mark.</summary>
  internal bool TryMark(Entity entity, uint mark) {
    if (this[entity] == mark) {
      return false;
    }

    this[entity] = mark;
    return true;
  }
}

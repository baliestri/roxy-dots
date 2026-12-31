// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Numerics;

namespace Roxy.Entities.Transforms;

/// <summary>Reads what the second step needs of any entity of a hierarchy.</summary>
internal readonly ref struct HierarchyReader(
  ReadLookup<LocalTransform> locals,
  ReadLookup<WorldTransform> worlds,
  ReadLookup<Parent> parents,
  ReadBufferLookup<Child> children) {
  private readonly ReadBufferLookup<Child> _children = children;
  private readonly ReadLookup<LocalTransform> _locals = locals;
  private readonly ReadLookup<Parent> _parents = parents;
  private readonly ReadLookup<WorldTransform> _worlds = worlds;

  internal bool TryGetParent(Entity entity, out Entity parent) {
    var link = _parents.Find(entity);
    parent = link.HasValue ? link.Value.Value : default;
    return link.HasValue;
  }

  internal bool TryGetChildren(Entity entity, out ReadBuffer<Child> children)
    => _children.TryFind(entity, out children);

  /// <summary>The local transform of an entity that has both. One without either only passes on the ones above.</summary>
  internal bool TryGetLocal(Entity entity, out LocalTransform local) {
    var found = _locals.Find(entity);
    if (!found.HasValue ||
        !_worlds.Has(entity)) {
      local = default;
      return false;
    }

    local = found.Value;
    return true;
  }

  /// <summary>Writes the world transform of an entity that has both transforms, below <paramref name="above" />.</summary>
  internal bool TryCompute(Entity entity, in Matrix4x4? above, WriteLookup<WorldTransform> worlds,
    out Matrix4x4 world) {
    var local = _locals.Find(entity);
    // Finding it to write is one lookup less than asking for it first, and marks nothing when there is none.
    var target = local.HasValue ? worlds.Find(entity) : default;
    if (!target.HasValue) {
      world = default;
      return false;
    }

    world = TransformMath.ToWorld(in local.Value, in above);
    target.Value.Value = world;
    return true;
  }

  /// <summary>Whether an entity without a local transform still has what was computed from the one it had.</summary>
  internal bool HasStaleWorld(Entity entity) {
    var found = _worlds.Find(entity);
    return found.HasValue && found.Value.Value.M44 != 0;
  }

  /// <summary>The world transform of an entity that has both.</summary>
  internal bool TryGetWorld(Entity entity, out Matrix4x4 world) {
    var found = _worlds.Find(entity);
    if (!found.HasValue ||
        !_locals.Has(entity)) {
      world = default;
      return false;
    }

    world = found.Value.Value;
    return true;
  }
}

// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Numerics;
using System.Runtime.InteropServices;

namespace Roxy.Entities.Transforms;

/// <summary>
///   The second step of the system: computes the world transforms of what moved, and of everything below it. The lists of
///   children agree with <see cref="Parent" /> by then, and there are no cycles.
/// </summary>
internal sealed class WorldTransformUpdate {
  private const uint VISITED = 1;
  private const uint MOVED = 2;
  private const uint BELOW_MOVED = 3;
  private const uint NOT_BELOW_MOVED = 4;

  // For an entity without both transforms, the nearest one above it that has them, or none.
  private readonly Dictionary<Entity, Entity> _anchors = [];
  private readonly ChangeQuery _children;
  private readonly PreparedQuery _compute;
  private readonly ChangeQuery _flat;
  private readonly FlatTransformWork _flatWork = new();
  private readonly ChangeQuery _groups;
  private readonly EntityMarks _marks = new();
  private readonly List<Moved> _moved = [];
  private readonly List<Entity> _path = [];
  private readonly Stack<Step> _pending = new();
  private readonly ChangeQuery _rootGroups;
  private readonly ChangeQuery _roots;
  private readonly List<Entity> _stale = [];

  internal WorldTransformUpdate(World world) {
    _flat = new ChangeQuery(Flat().Changed<LocalTransform>().Prepare(), Flat().Prepare());
    // Together, these select every entity of a hierarchy once.
    _children = new ChangeQuery(Children().Changed<LocalTransform>().Changed<Parent>().Prepare(), Children().Prepare());
    _roots = new ChangeQuery(Roots().Changed<LocalTransform>().Prepare(), Roots().Prepare());
    // Taking a transform away moves the entity to another chunk, which counts as a change of what it still has.
    _groups = new ChangeQuery(Groups().Changed<Parent>().Prepare(), Groups().Prepare());
    _rootGroups = new ChangeQuery(RootGroups().Changed<Child>().Prepare(), RootGroups().Prepare());
    _compute = world.Query().All<WorldTransform>().ReadLookup<LocalTransform>().WriteLookup<WorldTransform>()
      .ReadLookup<Parent>().ReadLookup<Child>().Prepare();

    QueryBuilder Flat() {
      return world.Query().Read<LocalTransform>().Write<WorldTransform>().None<Parent>().None<Child>();
    }

    QueryBuilder Children() {
      return Hierarchy().Read<LocalTransform>().OptionalRead<WorldTransform>().Read<Parent>();
    }

    QueryBuilder Roots() {
      return Hierarchy().Read<LocalTransform>().OptionalRead<WorldTransform>().All<Child>().None<Parent>();
    }

    QueryBuilder Groups() {
      return Hierarchy().None<LocalTransform>().Read<Parent>();
    }

    QueryBuilder RootGroups() {
      return Hierarchy().None<LocalTransform>().All<Child>().None<Parent>();
    }

    QueryBuilder Hierarchy() {
      return world.Query().ReadLookup<LocalTransform>().ReadLookup<WorldTransform>().ReadLookup<Parent>()
        .ReadLookup<Child>();
    }
  }

  /// <summary>Runs the step, over every entity instead of the changed ones if <paramref name="all" />.</summary>
  internal void Run(bool all) {
    using (var scope = _flat.Select(all).Write()) {
      scope.ForEachParallel(_flatWork);
    }

    _marks.Clear();
    _moved.Clear();
    _stale.Clear();
    _anchors.Clear();
    // Parents that moved save their children the comparison, so the ones that are not children come first.
    FindMoved(_roots.Select(all));
    FindMoved(_children.Select(all));
    FindMoved(_groups.Select(all));
    FindMoved(_rootGroups.Select(all));
    if (_moved.Count != 0 ||
        _stale.Count != 0) {
      Compute();
    }
  }

  /// <summary>
  ///   Compares each entity with what its transforms give now, with the parent where the last run left it. When the parent
  ///   is known to have moved too, the entity is computed below it anyway.
  /// </summary>
  private void FindMoved(PreparedQuery query) {
    using var scope = query.Read();
    foreach (var chunk in scope) {
      var reader = new HierarchyReader(chunk.ReadLookup<LocalTransform>(), chunk.ReadLookup<WorldTransform>(),
        chunk.ReadLookup<Parent>(), chunk.ReadBufferLookup<Child>());
      var entities = chunk.Entities;
      if (!chunk.Has<LocalTransform>()) {
        foreach (var entity in entities) {
          FindMovedBelow(in reader, entity);
          if (reader.HasStaleWorld(entity)) {
            _stale.Add(entity);
          }
        }

        continue;
      }

      if (!chunk.TryRead<WorldTransform>(out var worlds)) {
        foreach (var entity in entities) FindMovedBelow(in reader, entity);
        continue;
      }

      var locals = chunk.Read<LocalTransform>();
      var hasParent = chunk.Has<Parent>();
      var parents = hasParent ? chunk.Read<Parent>() : default;
      var parent = default(Entity);
      var above = default(Matrix4x4?);
      var isBelow = false;
      for (var row = 0; row < entities.Length; row++) {
        // Siblings tend to follow one another.
        if (hasParent &&
            parents[row].Value != parent) {
          parent = parents[row].Value;
          isBelow = _marks[parent] is MOVED or BELOW_MOVED;
          above = isBelow ? null : FindAbove(in reader, parent);
        }

        if (isBelow) {
          _marks[entities[row]] = BELOW_MOVED;
          continue;
        }

        MarkIfMoved(entities[row], parent, in locals[row], in above, in worlds[row].Value);
      }
    }
  }

  // The nearest entities with both transforms below one without.
  private void FindMovedBelow(in HierarchyReader reader, Entity group) {
    if (!_marks.TryMark(group, VISITED)) {
      return;
    }

    var above = FindAbove(in reader, group);
    _path.Clear();
    _path.Add(group);
    while (_path.Count > 0) {
      var current = _path[^1];
      _path.RemoveAt(_path.Count - 1);
      if (!reader.TryGetChildren(current, out var children)) {
        continue;
      }

      foreach (ref readonly var child in children.AsReadOnlySpan())
        if (reader.TryGetLocal(child.Value, out var local)) {
          reader.TryGetWorld(child.Value, out var world);
          MarkIfMoved(child.Value, current, in local, in above, in world);
        }
        else if (_marks.TryMark(child.Value, VISITED)) {
          _path.Add(child.Value);
        }
    }
  }

  private void MarkIfMoved(Entity entity, Entity parent, in LocalTransform local, in Matrix4x4? above,
    in Matrix4x4 current) {
    var world = TransformMath.ToWorld(in local, in above);
    if (!TransformMath.SameBits(in world, in current) &&
        _marks.TryMark(entity, MOVED)) {
      _moved.Add(new Moved(entity, parent));
    }
  }

  private void Compute() {
    using var scope = _compute.Write();
    // Lookups come with a chunk, but reach every entity. What is computed has a world transform, so there is one.
    foreach (var chunk in scope) {
      var reader = new HierarchyReader(chunk.ReadLookup<LocalTransform>(), chunk.ReadLookup<WorldTransform>(),
        chunk.ReadLookup<Parent>(), chunk.ReadBufferLookup<Child>());
      var worlds = chunk.WriteLookup<WorldTransform>();
      foreach (var (entity, parent) in _moved)
        if (!IsBelowMoved(in reader, parent)) {
          ComputeFrom(entity, parent, in reader, worlds);
        }

      // What is below was computed without them. If they get a local transform again, even the same one, they have to
      // differ from what it gives, or nothing below would be computed again.
      foreach (var entity in _stale) worlds.Find(entity).Value = default;
      return;
    }
  }

  // Each entity on the way up remembers the answer, so no part of a path is followed twice.
  private bool IsBelowMoved(in HierarchyReader reader, Entity parent) {
    _path.Clear();
    var isBelow = false;
    while (parent != default) {
      var mark = _marks[parent];
      if (mark is MOVED or BELOW_MOVED or NOT_BELOW_MOVED) {
        isBelow = mark != NOT_BELOW_MOVED;
        break;
      }

      _path.Add(parent);
      reader.TryGetParent(parent, out parent);
    }

    foreach (var visited in _path) _marks[visited] = isBelow ? BELOW_MOVED : NOT_BELOW_MOVED;
    return isBelow;
  }

  private void ComputeFrom(Entity top, Entity parent, in HierarchyReader reader, WriteLookup<WorldTransform> worlds) {
    _pending.Push(new Step(top, parent == default ? null : FindAbove(in reader, parent)));
    while (_pending.TryPop(out var step)) {
      var above = step.Above;
      if (reader.TryCompute(step.Entity, in above, worlds, out var world)) {
        above = world;
      }

      if (!reader.TryGetChildren(step.Entity, out var children)) {
        continue;
      }

      foreach (ref readonly var child in children.AsReadOnlySpan()) _pending.Push(new Step(child.Value, above));
    }
  }

  /// <summary>The world transform of an entity, or of the nearest one above it with both transforms, if any.</summary>
  private Matrix4x4? FindAbove(in HierarchyReader reader, Entity entity) {
    if (reader.TryGetWorld(entity, out var world)) {
      return world;
    }

    _path.Clear();
    Entity anchor;
    while (!_anchors.TryGetValue(entity, out anchor)) {
      _path.Add(entity);
      if (!reader.TryGetParent(entity, out entity)) {
        break;
      }

      if (reader.TryGetWorld(entity, out var _)) {
        anchor = entity;
        break;
      }
    }

    foreach (var group in _path) _anchors[group] = anchor;
    return anchor != default && reader.TryGetWorld(anchor, out world) ? world : null;
  }

  /// <summary>An entity to compute, and the world transform above it.</summary>
  [StructLayout(LayoutKind.Sequential)]
  private readonly record struct Step(Entity Entity, Matrix4x4? Above);

  /// <summary>An entity whose world transform is not the one of the last run, and its parent, if any.</summary>
  [StructLayout(LayoutKind.Sequential)]
  private readonly record struct Moved(Entity Entity, Entity Parent);
}

// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;

namespace Roxy.Entities.Transforms;

/// <summary>
///   The first step of the system: makes <see cref="Child" /> and <see cref="AttachedTo" /> agree with
///   <see cref="Parent" />, and destroys or detaches the children of destroyed parents. What can be refused is found
///   before
///   anything changes.
/// </summary>
internal sealed class HierarchyUpdate {
  private const uint SEEN = 1;
  private const uint ON_PATH = 2;
  private readonly PreparedQuery _allParents;

  private readonly List<Attachment> _attached = [];
  private readonly List<Entity> _childless = [];
  private readonly List<Entity> _destroyed = [];
  private readonly List<Entity> _detached = [];
  private readonly PreparedQuery _edit;
  private readonly List<Entity> _formerParents = [];
  private readonly PreparedQuery _left;
  private readonly List<Entity> _lostParents = [];
  private readonly PreparedQuery _lostParentsQuery;
  private readonly EntityMarks _marks = new();
  private readonly List<Entity> _newParents = [];
  private readonly List<Entity> _orphans = [];
  private readonly ChangeQuery _parents;
  private readonly List<Entity> _path = [];
  private readonly PreparedQuery _read;
  private readonly List<Entity> _survivors = [];
  private readonly PreparedQuery _unattached;
  private readonly World _world;
  private bool _hasUnattached;

  internal HierarchyUpdate(World world) {
    _world = world;
    _parents = new ChangeQuery(
      world.Query().Read<Parent>().OptionalRead<AttachedTo>().Changed<Parent>().Prepare(),
      world.Query().Read<Parent>().OptionalRead<AttachedTo>().Prepare());
    // Detached or destroyed.
    _left = world.Query().Read<AttachedTo>().None<Parent>().Prepare();
    _lostParentsQuery = world.Query().All<Child>().All<AwaitingCleanup>().Prepare();
    _allParents = world.Query().All<Child>().Prepare();
    _unattached = world.Query().All<Parent>().None<AttachedTo>().Prepare();
    _read = world.Query().All<Parent>().ReadLookup<Parent>().ReadLookup<Child>().Prepare();
    _edit = world.Query().Any<AttachedTo>().Any<Child>().ReadLookup<Parent>().ReadLookup<SurvivesParent>()
      .ReadLookup<WorldTransform>().WriteLookup<LocalTransform>().WriteLookup<AttachedTo>().WriteLookup<Child>()
      .Prepare();
  }

  /// <summary>Runs the step, over every <see cref="Parent" /> instead of the changed ones if <paramref name="all" />.</summary>
  internal void Run(bool all) {
    Clear();
    Collect(all);
    if (_attached.Count != 0) {
      Inspect();
    }

    // Nothing has changed until here, and nothing is refused from here on.
    foreach (var entity in _detached) _world.Remove<Parent>(entity);
    if (_hasUnattached) {
      _world.Add<AttachedTo>(_unattached);
    }

    foreach (var parent in _newParents) _world.Add<Child>(parent);
    if (_attached.Count != 0 ||
        _formerParents.Count != 0 ||
        _lostParents.Count != 0) {
      Edit();
    }

    // Before destroying, because an entity that awaits cleanup may be freed when it loses its last list.
    foreach (var parent in _childless) _world.Remove<Child>(parent);
    foreach (var entity in _survivors) _world.Remove<Parent>(entity);
    foreach (var entity in _destroyed) _world.Destroy(entity);
    if (!_left.IsEmpty()) {
      _world.Remove<AttachedTo>(_left);
    }

    if (!_lostParentsQuery.IsEmpty()) {
      _world.Remove<Child>(_lostParentsQuery);
    }
  }

  private void Clear() {
    _attached.Clear();
    _childless.Clear();
    _destroyed.Clear();
    _detached.Clear();
    _formerParents.Clear();
    _lostParents.Clear();
    _newParents.Clear();
    _orphans.Clear();
    _survivors.Clear();
    _hasUnattached = false;
  }

  /// <summary>Finds what changed since the last run, and refuses a parent of another World.</summary>
  private void Collect(bool all) {
    using (var scope = _parents.Select(all).Read()) {
      foreach (var chunk in scope) {
        var entities = chunk.Entities;
        var parents = chunk.Read<Parent>();
        var isAttached = chunk.TryRead<AttachedTo>(out var attachedTo);
        for (var row = 0; row < entities.Length; row++) {
          var parent = parents[row].Value;
          var former = isAttached ? attachedTo[row].Value : default;
          if (parent == default) {
            _detached.Add(entities[row]);
            AddFormerParent(former);
            continue;
          }

          // Before the comparison: in a snapshot whose handles were not mapped, both name the same foreign parent.
          if (parent.WorldId != _world.Id) {
            throw new InvalidOperationException(
              $"The parent of entity {entities[row].Index}:{entities[row].Generation} belongs to another World.");
          }

          if (parent == former) {
            continue;
          }

          _attached.Add(new Attachment(entities[row], parent));
          _hasUnattached |= !isAttached;
          AddFormerParent(former);
        }
      }
    }

    using (var scope = _left.Read()) {
      foreach (var chunk in scope) {
        foreach (ref readonly var attachedTo in chunk.Read<AttachedTo>()) AddFormerParent(attachedTo.Value);
      }
    }

    using (var scope = _lostParentsQuery.Read()) {
      foreach (var chunk in scope) _lostParents.AddRange(chunk.Entities);
    }

    if (all) {
      // The run that did not finish may have left any list with children that are gone, or without children.
      using var scope = _allParents.Read();
      foreach (var chunk in scope) _formerParents.AddRange(chunk.Entities);
    }
  }

  // Siblings that leave together tend to follow one another. The others are told apart once it is known which exist.
  private void AddFormerParent(Entity parent) {
    if (parent != default &&
        (_formerParents.Count == 0 || _formerParents[^1] != parent)) {
      _formerParents.Add(parent);
    }
  }

  /// <summary>Looks for cycles, and for the parents that get their first child.</summary>
  private void Inspect() {
    using var scope = _read.Read();
    // Lookups come with a chunk, but reach every entity. An entity was attached, so there is one.
    foreach (var chunk in scope) {
      FindCycle(chunk.ReadLookup<Parent>());
      var children = chunk.ReadBufferLookup<Child>();
      _marks.Clear();
      foreach (var (_, parent) in _attached)
        if (!children.Has(parent) &&
            _world.Exists(parent) &&
            _marks.TryMark(parent, SEEN)) {
          _newParents.Add(parent);
        }

      return;
    }
  }

  // Follows Parent upwards from each entity whose parent changed. A new cycle has at least one of them. It stops at what
  // an earlier path went through, so no entity is visited twice.
  private void FindCycle(ReadLookup<Parent> parents) {
    _marks.Clear();
    foreach (var (entity, _) in _attached) {
      _path.Clear();
      var current = entity;
      // Neither a root nor an entity that is not alive has a value.
      for (var parent = parents.Find(current); parent.HasValue; parent = parents.Find(current)) {
        var mark = _marks[current];
        if (mark == ON_PATH) {
          throw new HierarchyCycleException([.. _path[_path.IndexOf(current)..], current]);
        }

        if (mark == SEEN) {
          break;
        }

        _marks[current] = ON_PATH;
        _path.Add(current);
        current = parent.Value.Value;
      }

      foreach (var visited in _path) _marks[visited] = SEEN;
    }
  }

  /// <summary>Updates the lists in place, and finds what is left to detach and to destroy.</summary>
  private void Edit() {
    using var scope = _edit.Write();
    // As in Inspect. Something was attached, left, or lost its parent, and all of these select a chunk.
    foreach (var chunk in scope) {
      var parents = chunk.ReadLookup<Parent>();
      var children = chunk.ReadBufferLookup<Child>();
      var editable = chunk.WriteBufferLookup<Child>();
      RemoveFromFormerParents(parents, children, editable);
      AddToParents(editable, chunk.WriteLookup<AttachedTo>());
      FindOrphans(parents, children, in chunk);
      return;
    }
  }

  private void RemoveFromFormerParents(ReadLookup<Parent> parents, ReadBufferLookup<Child> children,
    WriteBufferLookup<Child> editable) {
    _marks.Clear();
    foreach (var former in _formerParents) {
      if (!children.Has(former) ||
          !_marks.TryMark(former, SEEN) ||
          !editable.TryFind(former, out var list)) {
        continue;
      }

      var span = list.AsSpan();
      var kept = 0;
      foreach (var child in span)
        if (IsChildOf(parents, child.Value, former)) {
          span[kept++] = child;
        }

      list.Resize(kept);
      if (kept == 0) {
        _childless.Add(former);
      }
    }
  }

  private void AddToParents(WriteBufferLookup<Child> editable, WriteLookup<AttachedTo> attachedTo) {
    foreach (var (entity, parent) in _attached) {
      // A destroyed parent may still have its list, and is not alive.
      if (!_world.Exists(parent) ||
          !editable.TryFind(parent, out var list)) {
        _orphans.Add(entity);
        continue;
      }

      list.Add(new Child { Value = entity });
      attachedTo.Find(entity).Value.Value = parent;
    }
  }

  // Runs once the lists of living parents are right, so that it also reaches what was just attached to an orphan.
  [SuppressMessage("ReSharper", "ForCanBeConvertedToForeach",
    Justification = "The loop adds to the list it walks, which an enumerator refuses.")]
  private void FindOrphans(ReadLookup<Parent> parents, ReadBufferLookup<Child> children, in QueryWriteChunk chunk) {
    foreach (var parent in _lostParents) AddChildren(parent, parents, children);
    var survives = chunk.ReadLookup<SurvivesParent>();
    var worlds = chunk.ReadLookup<WorldTransform>();
    var locals = chunk.WriteLookup<LocalTransform>();
    for (var index = 0; index < _orphans.Count; index++) {
      var orphan = _orphans[index];
      if (!survives.Has(orphan)) {
        _destroyed.Add(orphan);
        AddChildren(orphan, parents, children);
        continue;
      }

      _survivors.Add(orphan);
      var world = worlds.Find(orphan);
      // A world transform that was never computed is zero.
      if (!world.HasValue ||
          world.Value.Value.M44 == 0) {
        continue;
      }

      var local = locals.Find(orphan);
      if (local.HasValue) {
        local.Value = LocalTransform.FromMatrix(in world.Value.Value);
      }
    }

    // A parent that lost every child may have been given another one.
    for (var index = _childless.Count - 1; index >= 0; index--)
      if (children.TryFind(_childless[index], out var list) &&
          !list.IsEmpty) {
        _childless[index] = _childless[^1];
        _childless.RemoveAt(_childless.Count - 1);
      }
  }

  private void AddChildren(Entity parent, ReadLookup<Parent> parents, ReadBufferLookup<Child> children) {
    if (!children.TryFind(parent, out var list)) {
      return;
    }

    foreach (ref readonly var child in list.AsReadOnlySpan())
      if (IsChildOf(parents, child.Value, parent)) {
        _orphans.Add(child.Value);
      }
  }

  // False for a child that was destroyed, detached, or given to another parent.
  private static bool IsChildOf(ReadLookup<Parent> parents, Entity child, Entity parent) {
    var link = parents.Find(child);
    return link.HasValue && link.Value.Value == parent;
  }

  /// <summary>An entity that is not in the list of its parent yet.</summary>
  [StructLayout(LayoutKind.Sequential)]
  private readonly record struct Attachment(Entity Entity, Entity Parent);
}

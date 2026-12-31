// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Roxy.Entities.Transforms.Tests.Fixtures;

namespace Roxy.Entities.Transforms.Tests;

/// <summary>Random changes between runs, compared after each one with a simple model of the rules.</summary>
public sealed class ModelTests {
  [Theory]
  [InlineData(1, false)]
  [InlineData(2, false)]
  [InlineData(3, true)]
  [InlineData(4, true)]
  [InlineData(5, false)]
  [InlineData(6, true)]
  public void The_World_agrees_with_the_model(int seed, bool recorded) {
    using var hierarchy = new HierarchyWorld();
    var model = new Model(hierarchy, new Random(seed));
    for (var run = 0; run < 300; run++) {
      using (var changes = new HierarchyChanges(hierarchy.World, recorded)) {
        model.Change(changes);
      }

      model.Run();
      model.Compare();
    }
  }

  private sealed class Node {
    internal bool HasSocket;
    internal LocalTransform? Local;
    internal Entity Parent;
    internal bool Survives;

    /// <summary>The world transform as the component holds it, and null without the component.</summary>
    internal Matrix4x4? World;
  }

  private sealed class Model(HierarchyWorld hierarchy, Random random) {
    private readonly Dictionary<Entity, Node> _nodes = [];
    private uint _waiting;

    internal void Change(HierarchyChanges changes) {
      for (var index = random.Next(6); index > 0 && _nodes.Count < 120; index--) Create();
      // Changes to what an entity is made of are made at once, before the ones that may be recorded.
      for (var index = random.Next(5); index > 0; index--) ChangeTransforms(Pick());
      for (var index = random.Next(8); index > 0; index--) ChangeParent(changes, Pick());
      for (var index = random.Next(100) < 30 ? random.Next(4) : 0; index > 0; index--) Destroy(changes, Pick());
    }

    [SuppressMessage("Performance", "MA0160:Use TryGetValue",
      Justification = "Whether the parent lives is the question.")]
    internal void Run() {
      var cycle = FindCycle();
      if (cycle is { } broken) {
        Assert.Throws<HierarchyCycleException>(hierarchy.Run);
        hierarchy.World.Remove<Parent>(broken);
        _nodes[broken].Parent = default;
        Run();
        return;
      }

      hierarchy.Run();
      Entity[] orphans;
      while ((orphans = [.. Orphans()]).Length > 0)
        foreach (var orphan in orphans) {
          var node = _nodes[orphan];
          if (!node.Survives) {
            Forget(orphan);
            continue;
          }

          node.Parent = default;
          if (node is { Local: not null, World: { M44: 1 } world }) {
            node.Local = LocalTransform.FromMatrix(in world);
          }
        }

      foreach (var node in _nodes.Values)
        if (node is { Local: not null, World: not null }) {
          node.World = WorldOf(node);
        }

      foreach (var (entity, node) in _nodes)
        if (node is { Local: null, World: not null } &&
            (node.Parent != default || _nodes.Values.Any(other => other.Parent == entity))) {
          node.World = default(Matrix4x4);
        }

      IEnumerable<Entity> Orphans() {
        return _nodes.Where(pair => pair.Value.Parent != default && !_nodes.ContainsKey(pair.Value.Parent))
          .Select(static pair => pair.Key);
      }
    }

    internal void Compare() {
      hierarchy.Verify();
      Assert.Equal((uint)_nodes.Count, hierarchy.World.EntityCount);
      Assert.Equal(_waiting, hierarchy.AwaitingCleanup);
      using var read = hierarchy.World.Read();
      foreach (var (entity, node) in _nodes) {
        Assert.True(hierarchy.World.Exists(entity));
        Assert.Equal(node.Parent, read.Has<Parent>(entity) ? read.Get<Parent>(entity).Value : default);
        Assert.Equal(node.Local, read.Has<LocalTransform>(entity) ? read.Get<LocalTransform>(entity) : null);
        Assert.Equal(node.World is not null, read.Has<WorldTransform>(entity));
        if (node.World is { } world) {
          HierarchyWorld.AssertSameBits(world, read.Get<WorldTransform>(entity).Value);
        }
      }
    }

    private void Create() {
      var world = hierarchy.World;
      var entity = world.Create();
      var node = new Node { Survives = random.Next(4) == 0, HasSocket = random.Next(6) == 0 };
      _nodes.Add(entity, node);
      if (node.Survives) {
        world.Add<SurvivesParent>(entity);
      }

      if (node.HasSocket) {
        world.Add<Socket>(entity);
      }

      if (random.Next(8) != 0) {
        node.Local = NextLocal();
        world.Add(entity, node.Local.Value);
        node.World = default(Matrix4x4);
        world.Add<WorldTransform>(entity);
      }

      if (random.Next(3) != 0) {
        node.Parent = Pick();
        world.Add(entity, new Parent { Value = node.Parent });
      }
    }

    private void ChangeTransforms(Entity entity) {
      var world = hierarchy.World;
      var node = _nodes[entity];
      if (node.Local is not null &&
          random.Next(4) != 0) {
        node.Local = NextLocal();
        hierarchy.Set(entity, node.Local.Value);
      }
      else if (random.Next(2) == 0) {
        if (node.Local is null) {
          node.Local = NextLocal();
          world.Add(entity, node.Local.Value);
        }
        else {
          node.Local = null;
          world.Remove<LocalTransform>(entity);
        }
      }
      else if (node.World is null) {
        node.World = default(Matrix4x4);
        world.Add<WorldTransform>(entity);
      }
      else {
        node.World = null;
        world.Remove<WorldTransform>(entity);
      }
    }

    private void ChangeParent(HierarchyChanges changes, Entity entity) {
      var node = _nodes[entity];
      var parent = Pick();
      if (node.Parent == default) {
        changes.Attach(entity, parent);
      }
      else if (random.Next(3) == 0) {
        changes.Detach(entity);
        parent = default;
      }
      else {
        changes.Move(entity, parent);
      }

      node.Parent = parent;
    }

    private void Destroy(HierarchyChanges changes, Entity entity) {
      if (_nodes.Count < 2) {
        return;
      }

      changes.Destroy(entity);
      Forget(entity);
    }

    private void Forget(Entity entity) {
      _waiting += _nodes[entity].HasSocket ? 1u : 0;
      _nodes.Remove(entity);
    }

    private Entity? FindCycle() {
      foreach (var start in _nodes.Keys) {
        var seen = new HashSet<Entity>();
        var current = start;
        while (_nodes.TryGetValue(current, out var node) &&
               node.Parent != default) {
          if (!seen.Add(current)) {
            return current;
          }

          current = node.Parent;
        }
      }

      return null;
    }

    private Matrix4x4 WorldOf(Node node) {
      var local = node.Local!.Value.ToMatrix();
      for (var parent = node.Parent; parent != default;) {
        var above = _nodes[parent];
        if (above is { Local: not null, World: not null }) {
          var world = WorldOf(above);
          return TransformMath.Multiply(in local, in world);
        }

        parent = above.Parent;
      }

      return local;
    }

    private Entity Pick()
      => _nodes.Keys.ElementAt(random.Next(_nodes.Count));

    private LocalTransform NextLocal()
      => new() {
        Position = new Vector3(random.Next(-5, 5), random.Next(-5, 5), random.Next(-5, 5)),
        Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, random.Next(8)),
        Scale = new Vector3(random.Next(1, 3), 1, 1)
      };
  }
}

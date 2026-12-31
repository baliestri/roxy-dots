// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Numerics;
using System.Runtime.InteropServices;
using Roxy.Entities.Memory;

namespace Roxy.Entities.Transforms.Tests.Fixtures;

/// <summary>
///   A World with the system prepared by hand, and what the tests ask of it. <see cref="Verify" /> checks every entity
///   against a recursive computation that does not use the lists of children.
/// </summary>
internal sealed class HierarchyWorld : IDisposable {
  private readonly PreparedQuery _changedWorlds;
  private readonly PreparedQuery _living;
  private readonly TransformSystem.Runner _runner;

  internal HierarchyWorld(WorkerPool? workers = null, INativeAllocator? allocator = null) {
    Runtime = Build(workers);
    World = allocator is null ? Runtime.CreateWorld() : Runtime.CreateWorld(allocator);
    _runner = TransformSystem.Prepare(World);
    _changedWorlds = World.Query().Read<WorldTransform>().Changed<WorldTransform>().Prepare();
    _living = World.Query().Prepare();
    Waiting = World.Query().All<AttachedTo>().None<Parent>().Prepare();
    WaitingParents = World.Query().All<Child>().All<AwaitingCleanup>().Prepare();
  }

  internal Runtime Runtime { get; }

  internal World World { get; }

  /// <summary>The entities that were attached and no longer have a parent.</summary>
  internal PreparedQuery Waiting { get; }

  internal PreparedQuery WaitingParents { get; }

  internal uint AwaitingCleanup => World.GetStatistics().AwaitingCleanupCount;

  public void Dispose()
    => World.Dispose();

  internal static Runtime Build(WorkerPool? workers = null) {
    var builder = new RuntimeBuilder().AddModule<TransformModule>().AddModule<TestModule>();
    return (workers is null ? builder : builder.UseWorkers(workers)).Build();
  }

  internal static LocalTransform At(float x, float y = 0, float z = 0)
    => LocalTransform.Identity with { Position = new Vector3(x, y, z) };

  internal void Run()
    => _runner.Run();

  /// <summary>Runs the system and checks every entity.</summary>
  internal void RunAndVerify() {
    Run();
    Verify();
  }

  /// <summary>Creates an entity with both transforms.</summary>
  internal Entity Spawn(LocalTransform local, Entity parent = default) {
    var entity = World.Create();
    World.Add(entity, local);
    World.Add<WorldTransform>(entity);
    if (parent != default) {
      World.Add(entity, new Parent { Value = parent });
    }

    return entity;
  }

  /// <summary>Creates an entity without transforms.</summary>
  internal Entity SpawnGroup(Entity parent = default) {
    var entity = World.Create();
    if (parent != default) {
      World.Add(entity, new Parent { Value = parent });
    }

    return entity;
  }

  /// <summary>Creates a chain in which each entity is a child of the one before it.</summary>
  internal Entity[] SpawnChain(int length, LocalTransform local) {
    var chain = new Entity[length];
    for (var index = 0; index < length; index++) chain[index] = Spawn(local, index == 0 ? default : chain[index - 1]);
    return chain;
  }

  internal T Get<T>(Entity entity) where T : unmanaged, IComponent {
    using var read = World.Read();
    return read.Get<T>(entity);
  }

  internal void Set<T>(Entity entity, T value) where T : unmanaged, IComponent {
    using var write = World.Write();
    write.Set(entity, value);
  }

  internal bool Has<T>(Entity entity) where T : unmanaged, IComponent {
    using var read = World.Read();
    return read.Has<T>(entity);
  }

  internal Vector3 PositionOf(Entity entity)
    => Get<WorldTransform>(entity).Value.Translation;

  internal Entity[] ChildrenOf(Entity entity) {
    using var read = World.Read();
    return read.Has<Child>(entity)
      ? MemoryMarshal.Cast<Child, Entity>(read.GetBuffer<Child>(entity).AsReadOnlySpan()).ToArray()
      : [];
  }

  /// <summary>How many entities are in a chunk whose world transforms were written since the last time this was asked.</summary>
  internal int CountChangedWorlds() {
    var changed = 0;
    using var scope = _changedWorlds.Read();
    foreach (var chunk in scope) changed += chunk.Count;
    return changed;
  }

  internal List<Entity> Living() {
    var entities = new List<Entity>();
    using var scope = _living.Read();
    foreach (var chunk in scope) entities.AddRange(chunk.Entities);
    return entities;
  }

  /// <summary>Checks the lists and the world transform of every living entity.</summary>
  internal void Verify() {
    var living = Living();
    var children = new Dictionary<Entity, HashSet<Entity>>();
    var worlds = new Dictionary<Entity, Matrix4x4?>();
    using var read = World.Read();
    foreach (var entity in living) {
      Assert.Equal(read.Has<Parent>(entity), read.Has<AttachedTo>(entity));
      if (!read.Has<Parent>(entity)) {
        continue;
      }

      var parent = read.Get<Parent>(entity).Value;
      Assert.True(World.Exists(parent));
      Assert.Equal(parent, read.Get<AttachedTo>(entity).Value);
      if (!children.TryGetValue(parent, out var siblings)) {
        children.Add(parent, siblings = []);
      }

      siblings.Add(entity);
    }

    foreach (var entity in living) {
      Assert.Equal(children.ContainsKey(entity), read.Has<Child>(entity));
      if (children.TryGetValue(entity, out var expected)) {
        var actual = MemoryMarshal.Cast<Child, Entity>(read.GetBuffer<Child>(entity).AsReadOnlySpan()).ToArray();
        Assert.Equal(expected.Count, actual.Length);
        Assert.True(expected.SetEquals(actual));
      }

      if (IsPlaced(read, entity)) {
        AssertSameBits(WorldOf(read, entity, worlds)!.Value, read.Get<WorldTransform>(entity).Value);
      }
    }
  }

  internal static void AssertSameBits(Matrix4x4 expected, Matrix4x4 actual)
    => Assert.True(
      MemoryMarshal.AsBytes(new ReadOnlySpan<Matrix4x4>(in expected))
        .SequenceEqual(MemoryMarshal.AsBytes(new ReadOnlySpan<Matrix4x4>(in actual))),
      $"Expected {expected}, but was {actual}.");

  private static bool IsPlaced(ReadScope read, Entity entity)
    => read.Has<LocalTransform>(entity) && read.Has<WorldTransform>(entity);

  // Follows Parent, with a stack instead of recursion because a chain can be long.
  private static Matrix4x4? WorldOf(ReadScope read, Entity entity, Dictionary<Entity, Matrix4x4?> worlds) {
    var path = new Stack<Entity>();
    var current = entity;
    while (!worlds.ContainsKey(current)) {
      path.Push(current);
      if (!read.Has<Parent>(current)) {
        break;
      }

      current = read.Get<Parent>(current).Value;
    }

    var world = worlds.GetValueOrDefault(current);
    while (path.TryPop(out var next)) {
      if (IsPlaced(read, next)) {
        var local = read.Get<LocalTransform>(next).ToMatrix();
        world = world is { } parent ? TransformMath.Multiply(in local, in parent) : local;
      }

      worlds.Add(next, world);
    }

    return world;
  }
}

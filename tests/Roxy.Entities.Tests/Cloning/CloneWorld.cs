// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Numerics;
using System.Runtime.InteropServices;
using Roxy.Entities.Diagnostics;
using Roxy.Entities.Tests.Fixtures;
using static Roxy.Entities.Tests.Fixtures.CleanupComponents;
using static Roxy.Entities.Tests.Fixtures.CloneComponents;
using static Roxy.Entities.Tests.Fixtures.EnableableComponents;
using static Roxy.Entities.Tests.Fixtures.ReferenceComponents;
using static Roxy.Entities.Tests.Fixtures.TestBuffers;

namespace Roxy.Entities.Tests.Cloning;

/// <summary>A World with every kind of component, whose native memory is checked when it is disposed.</summary>
internal sealed class CloneWorld : IDisposable {
  /// <summary>What no copy has.</summary>
  private readonly static string[] _cleanup = [nameof(Body), nameof(Tracked), nameof(Voice), nameof(Rider)];

  internal CloneWorld(Runtime? runtime = null)
    => World = (runtime ?? CreateCloneRuntime()).CreateWorld(Allocator, Faults);

  internal TrackingNativeAllocator Allocator { get; } = new();
  internal PreparationFaults Faults { get; } = new();
  internal World World { get; }

  /// <summary>How many allocations a test made fail, which count as calls and are never freed.</summary>
  internal int FailedAllocations { get; set; }

  public void Dispose() {
    World.ValidateInvariants();
    World.Dispose();
    Assert.Equal(0, Allocator.ActiveBlocks);
    Assert.Equal(Allocator.AllocateCalls - FailedAllocations, Allocator.FreeCalls);
  }

  internal Entity Create(params ReadOnlySpan<Action<World, Entity>> additions) {
    var entity = World.Create();
    foreach (var add in additions) add(World, entity);
    return entity;
  }

  internal void SetEnabled<T>(Entity entity, bool enabled) where T : unmanaged, IEnableableComponent {
    using var write = World.Write();
    write.SetEnabled<T>(entity, enabled);
  }

  internal T Get<T>(Entity entity) where T : unmanaged, IComponent {
    using var read = World.Read();
    return read.Get<T>(entity);
  }

  internal T[] GetBuffer<T>(Entity entity) where T : unmanaged, IBufferElement {
    using var read = World.Read();
    return read.GetBuffer<T>(entity).AsReadOnlySpan().ToArray();
  }

  internal bool Has<T>(Entity entity) where T : unmanaged, IComponent {
    using var read = World.Read();
    return read.Has<T>(entity);
  }

  /// <summary>An entity with a component of every kind, whose buffers are inside and outside its chunk.</summary>
  internal Entity CreateFull(int number, int items = INLINE_ITEMS + 3) {
    var entity = Create(
      (world, target) => world.Add(target, new Position(new Vector3(number, 1, 2))),
      (world, target) => world.Add(target, new Health(number)),
      static (world, target) => world.Add<Player>(target),
      (world, target) => world.Add(target, new Stunned(number)),
      static (world, target) => world.Add<Visible>(target),
      (world, target) => world.AddBuffer(target, Items(items, number)),
      (world, target) => world.AddBuffer(target, [new Outside(number), new Outside(number + 1)]),
      static (world, target) => world.AddBuffer<Link>(target, []),
      (world, target) => world.Add(target, new Reading(number, 0.5f)));
    SetEnabled<Stunned>(entity, number % 2 == 0);
    SetEnabled<Visible>(entity, number % 3 == 0);
    return entity;
  }

  /// <summary>
  ///   Everything an entity has, by component: its bytes, or the ones of its elements, and whether it is enabled. The
  ///   expected state of a copy leaves out what is never copied.
  /// </summary>
  internal SortedDictionary<string, string> Describe(Entity entity, bool isCopied = false) {
    var described = new SortedDictionary<string, string>(StringComparer.Ordinal);
    using var read = World.Read();
    AddValue<Position>(described, read, entity);
    AddValue<Health>(described, read, entity);
    AddValue<Reading>(described, read, entity);
    AddValue<Body>(described, read, entity);
    AddValue<Pair>(described, read, entity);
    AddValue<Unmapped>(described, read, entity);
    AddValue<Tank>(described, read, entity);
    AddValue<Stunned>(described, read, entity);
    AddValue<Socket>(described, read, entity);
    AddTag<Player>(described, read, entity);
    AddTag<Tracked>(described, read, entity);
    AddTag<Visible>(described, read, entity);
    AddState<Stunned>(described, read, entity);
    AddState<Socket>(described, read, entity);
    AddState<Visible>(described, read, entity);
    AddElements<Item>(described, read, entity);
    AddElements<Outside>(described, read, entity);
    AddElements<Link>(described, read, entity);
    AddElements<Seat>(described, read, entity);
    AddElements<Voice>(described, read, entity);
    AddElements<Wheel>(described, read, entity);
    AddElements<Rider>(described, read, entity);
    if (isCopied) {
      foreach (var name in _cleanup) described.Remove(name);
    }

    return described;
  }

  /// <summary>The rows, stamps, and memory of the World, which a failure has to leave as they were.</summary>
  internal string DescribeStorage(params ReadOnlySpan<Entity> entities) {
    var statistics = World.GetStatistics();
    var described = new List<string> {
      $"{statistics.EntityCount} {statistics.AwaitingCleanupCount} {statistics.ChunkCount} {statistics.ActivePayloadBytes}",
      $"{statistics.BufferBlockCount} {statistics.BufferBytes} {Allocator.ActiveBlocks}"
    };
    foreach (var entity in entities) {
      described.Add(World.RequireLocation(entity).ToString());
      if (World.Exists(entity)) {
        described.Add(string.Join(',', Describe(entity)));
        described.Add(Has<Health>(entity) ? World.GetColumnVersion<Health>(entity).ToString("D", null) : "");
      }
    }

    return string.Join(';', described);
  }

  private static void AddValue<T>(SortedDictionary<string, string> described, ReadScope read, Entity entity)
    where T : unmanaged, IComponent {
    if (read.Has<T>(entity)) {
      var value = read.Get<T>(entity);
      described[typeof(T).Name] = Convert.ToHexString(MemoryMarshal.AsBytes(new ReadOnlySpan<T>(in value)));
    }
  }

  private static void AddTag<T>(SortedDictionary<string, string> described, ReadScope read, Entity entity)
    where T : unmanaged, IComponent {
    if (read.Has<T>(entity)) {
      described[typeof(T).Name] = "";
    }
  }

  private static void AddState<T>(SortedDictionary<string, string> described, ReadScope read, Entity entity)
    where T : unmanaged, IEnableableComponent {
    if (read.Has<T>(entity)) {
      described[typeof(T).Name] += read.IsEnabled<T>(entity) ? " enabled" : " disabled";
    }
  }

  private static void AddElements<T>(SortedDictionary<string, string> described, ReadScope read, Entity entity)
    where T : unmanaged, IBufferElement {
    if (read.Has<T>(entity)) {
      var elements = read.GetBuffer<T>(entity).AsReadOnlySpan();
      described[typeof(T).Name] = $"{elements.Length} {Convert.ToHexString(MemoryMarshal.AsBytes(elements))}";
    }
  }
}

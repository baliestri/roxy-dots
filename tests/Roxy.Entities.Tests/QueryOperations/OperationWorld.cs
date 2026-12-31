// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Roxy.Entities.Diagnostics;
using Roxy.Entities.Tests.Fixtures;
using static Roxy.Entities.Tests.Fixtures.CleanupComponents;
using static Roxy.Entities.Tests.Fixtures.EnableableComponents;
using static Roxy.Entities.Tests.Fixtures.TestBuffers;

namespace Roxy.Entities.Tests.QueryOperations;

/// <summary>
///   A World with every kind of component, and what each of its entities looks like from the outside. Two built with the
///   same seed have the same history, so one can be changed by query and the other entity by entity.
/// </summary>
internal sealed class OperationWorld : IDisposable {
  internal OperationWorld(int count = 0, int seed = 1) {
    World = CreateOperationRuntime().CreateWorld(Allocator, Faults);
    var random = new Random(seed);
    for (var index = 0; index < count; index++) Entities.Add(CreateRandom(random, index));
  }

  internal TrackingNativeAllocator Allocator { get; } = new();
  internal PreparationFaults Faults { get; } = new();
  internal World World { get; }
  internal List<Entity> Entities { get; } = [];

  /// <summary>How many allocations a test made fail, which count as calls and are never freed.</summary>
  internal int FailedAllocations { get; set; }

  public void Dispose() {
    World.Dispose();
    Assert.Equal(0, Allocator.ActiveBlocks);
    Assert.Equal(Allocator.AllocateCalls - FailedAllocations, Allocator.FreeCalls);
  }

  internal static Runtime CreateOperationRuntime()
    => new RuntimeBuilder()
      .RegisterComponent<Position>(nameof(Position))
      .RegisterComponent<Body>(nameof(Body))
      .RegisterComponent<Health>(nameof(Health))
      .RegisterComponent<Sound>(nameof(Sound))
      .RegisterTag<Player>(nameof(Player))
      .RegisterTag<Tracked>(nameof(Tracked))
      .RegisterComponent<Stunned>(nameof(Stunned))
      .RegisterTag<Visible>(nameof(Visible))
      .RegisterBuffer<Item>(nameof(Item), inlineCapacity: INLINE_ITEMS)
      .RegisterBuffer<Voice>(nameof(Voice), inlineCapacity: INLINE_VOICES)
      .RegisterComponent<Oversized>(nameof(Oversized))
      .Build();

  internal Entity[] Fill(int count, Action<World, Entity, int> add) {
    var created = new Entity[count];
    for (var index = 0; index < count; index++) {
      created[index] = World.Create();
      add(World, created[index], index);
    }

    Entities.AddRange(created);
    return created;
  }

  internal void SetEnabled<T>(Entity entity, bool enabled) where T : unmanaged, IEnableableComponent {
    using var write = World.Write();
    write.SetEnabled<T>(entity, enabled);
  }

  /// <summary>Everything a failed change must leave as it was, down to the row of each entity.</summary>
  internal string CaptureStorage() {
    var statistics = World.GetStatistics();
    var locations = Entities.Select(entity
      => World.Exists(entity) || World.IsAwaitingCleanup(entity) ? World.RequireLocation(entity).ToString() : "gone");
    var versions = Entities.Where(World.Exists).Select(entity =>
    {
      using var read = World.Read();
      return (read.Has<Health>(entity) ? World.GetColumnVersion<Health>(entity) : 0,
        read.Has<Stunned>(entity) ? World.GetColumnVersion<Stunned>(entity) : 0,
        read.Has<Item>(entity) ? World.GetColumnVersion<Item>(entity) : 0);
    });
    return string.Join(';', [
      $"{statistics.EntityCount} {statistics.AwaitingCleanupCount} {statistics.AllocatedSlots} {statistics.ChunkCount}",
      $"{statistics.ActivePayloadBytes} {statistics.BufferBlockCount} {statistics.BufferBytes} {Allocator.ActiveBlocks}",
      .. locations, .. versions.Select(static version => version.ToString())
    ]);
  }

  /// <summary>What every entity ever created looks like now.</summary>
  internal State[] Capture()
    => [.. Entities.Select(Capture)];

  internal State Capture(Entity entity) {
    var exists = World.Exists(entity);
    if (!exists &&
        !World.IsAwaitingCleanup(entity)) {
      return new State();
    }

    using var read = World.Read();
    return new State {
      Exists = exists,
      Awaits = !exists,
      Position = read.Has<Position>(entity) ? read.Get<Position>(entity).Value : null,
      Body = read.Has<Body>(entity) ? read.Get<Body>(entity) : null,
      Health = read.Has<Health>(entity) ? read.Get<Health>(entity).Value : null,
      Sound = read.Has<Sound>(entity) ? read.Get<Sound>(entity) : null,
      Player = read.Has<Player>(entity),
      Tracked = read.Has<Tracked>(entity),
      Stunned = read.Has<Stunned>(entity) ? read.Get<Stunned>(entity).Seconds : null,
      IsStunnedEnabled = read.Has<Stunned>(entity) && read.IsEnabled<Stunned>(entity),
      Visible = read.Has<Visible>(entity),
      IsVisibleEnabled = read.Has<Visible>(entity) && read.IsEnabled<Visible>(entity),
      Items = read.Has<Item>(entity) ? string.Join(' ', read.GetBuffer<Item>(entity).AsReadOnlySpan().ToArray()) : null,
      Voices = read.Has<Voice>(entity)
        ? string.Join(' ', read.GetBuffer<Voice>(entity).AsReadOnlySpan().ToArray())
        : null
    };
  }

  /// <summary>Compares what every entity looks like now with <paramref name="expected" />.</summary>
  // The text of an entity is only made for a failure, because it takes longer than everything else these tests do.
  internal void AssertCaptured(State[] expected, string context = "") {
    var actual = Capture();
    Assert.Equal(expected.Length, actual.Length);
    for (var index = 0; index < expected.Length; index++)
      if (expected[index] != actual[index]) {
        Assert.Fail($"Entity {index}: {expected[index]} became {actual[index]}. {context}");
      }
  }

  /// <summary>The entities a traversal selects, which advances the memory of the query.</summary>
  internal static List<Entity> Traverse(PreparedQuery query, bool writes = false) {
    var selected = new List<Entity>();
    if (writes) {
      using var scope = query.Write();
      foreach (var chunk in scope) {
        var rows = chunk.SelectedRows();
        for (var row = 0; row < chunk.Count; row++)
          if (rows.Contains(row)) {
            selected.Add(chunk.Entities[row]);
          }
      }

      return selected;
    }

    using (var scope = query.Read()) {
      foreach (var chunk in scope) {
        var rows = chunk.SelectedRows();
        for (var row = 0; row < chunk.Count; row++)
          if (rows.Contains(row)) {
            selected.Add(chunk.Entities[row]);
          }
      }
    }

    return selected;
  }

  private Entity CreateRandom(Random random, int index) {
    var entity = World.Create();
    if (random.Next(2) == 0) {
      World.Add(entity, new Position(new Vector3(index, 1, 2)));
    }

    if (random.Next(2) == 0) {
      World.Add(entity, new Health(index));
    }

    if (random.Next(3) == 0) {
      World.Add<Player>(entity);
    }

    if (random.Next(2) == 0) {
      World.Add(entity, new Stunned(index));
      SetEnabled<Stunned>(entity, random.Next(3) != 0);
    }

    if (random.Next(3) == 0) {
      World.Add<Visible>(entity);
      SetEnabled<Visible>(entity, random.Next(2) != 0);
    }

    if (random.Next(3) == 0) {
      World.AddBuffer(entity, Items(random.Next(9), index));
    }

    if (random.Next(4) == 0) {
      World.Add(entity, new Body(index));
    }

    if (random.Next(5) == 0) {
      World.AddBuffer(entity, Voices(random.Next(5)));
    }

    if (random.Next(5) == 0) {
      World.Destroy(entity);
    }

    return entity;
  }

  [SuppressMessage("ReSharper", "UnusedAutoPropertyAccessor.Global",
    Justification = "Tests compare states through record equality.")]
  internal sealed record State {
    internal bool Exists { get; init; }
    internal bool Awaits { get; init; }
    internal Vector3? Position { get; init; }
    internal Body? Body { get; init; }
    internal int? Health { get; init; }
    internal Sound? Sound { get; init; }
    internal bool Player { get; init; }
    internal bool Tracked { get; init; }
    internal float? Stunned { get; init; }
    internal bool IsStunnedEnabled { get; init; }
    internal bool Visible { get; init; }
    internal bool IsVisibleEnabled { get; init; }
    internal string? Items { get; init; }
    internal string? Voices { get; init; }
  }
}

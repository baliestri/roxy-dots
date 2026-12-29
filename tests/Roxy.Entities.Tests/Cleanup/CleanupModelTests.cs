// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Tests.Fixtures;
using static Roxy.Entities.Tests.Fixtures.CleanupComponents;

namespace Roxy.Entities.Tests.Cleanup;

/// <summary>Random operations against a model that follows the rules one component at a time.</summary>
public sealed class CleanupModelTests {
  private const int STEPS = 4000;

  [Theory]
  [InlineData(1, false)]
  [InlineData(44, false)]
  [InlineData(1, true)]
  [InlineData(44, true)]
  public void Random_operations_match_a_model(int seed, bool recorded) {
    var allocator = new TrackingNativeAllocator();
    using (var world = CreateCleanupRuntime().CreateWorld(allocator)) {
      using var commands = world.CreateCommandBuffer();
      var random = new Random(seed);
      var model = new Dictionary<Entity, Row>();
      var handles = new List<Entity>();
      for (var step = 0; step < STEPS; step++) {
        if (handles.Count == 0 ||
            random.Next(5) == 0) {
          var created = world.Create();
          handles.Add(created);
          model.Add(created, new Row());
          continue;
        }

        // Older handles come up too, so that dead entities are asked for as well.
        var entity = handles[random.Next(Math.Max(0, handles.Count - 40), handles.Count)];
        var operation = (Operation)random.Next(7);
        var expected = Apply(model, entity, operation, step);
        var actual = recorded
          ? Play(commands, entity, operation, step)
          : Succeeds(world, entity, operation, step);
        Assert.True(expected == actual, $"Seed {seed}, step {step}: {operation}");
        if (step % 50 == 0) {
          AssertMatches(world, model, handles);
        }
      }

      AssertMatches(world, model, handles);
      Assert.Contains(model.Values, static row => row.IsDestroyed);
    }

    Assert.Equal(0, allocator.ActiveBlocks);
  }

  // Returns whether the operation is allowed.
  private static bool Apply(Dictionary<Entity, Row> model, Entity entity, Operation operation, int value) {
    if (!model.TryGetValue(entity, out var row)) {
      return false;
    }

    switch (operation) {
      case Operation.Destroy when !row.IsDestroyed:
        (row.IsDestroyed, row.Health) = (true, null);
        break;
      case Operation.AddHealth when row is { IsDestroyed: false, Health: null }: row.Health = value; break;
      case Operation.RemoveHealth when row.Health is not null: row.Health = null; break;
      case Operation.AddBody when row is { IsDestroyed: false, Body: null }: row.Body = value; break;
      case Operation.RemoveBody when row.Body is not null: row.Body = null; break;
      case Operation.AddVoices when row is { IsDestroyed: false, Voices: null }: row.Voices = value % 6; break;
      case Operation.RemoveVoices when row.Voices is not null: row.Voices = null; break;
      default: return false;
    }

    if (row is { IsDestroyed: true, Body: null, Voices: null }) {
      model.Remove(entity);
    }

    return true;
  }

  private static void Apply(World world, Entity entity, Operation operation, int value) {
    switch (operation) {
      case Operation.Destroy: world.Destroy(entity); break;
      case Operation.AddHealth: world.Add(entity, new Health(value)); break;
      case Operation.RemoveHealth: world.Remove<Health>(entity); break;
      case Operation.AddBody: world.Add(entity, new Body(value)); break;
      case Operation.RemoveBody: world.Remove<Body>(entity); break;
      case Operation.AddVoices: world.AddBuffer(entity, Voices(value % 6)); break;
      case Operation.RemoveVoices: world.Remove<Voice>(entity); break;
      default: throw new ArgumentOutOfRangeException(nameof(operation));
    }
  }

  private static bool Succeeds(World world, Entity entity, Operation operation, int value)
    => Record.Exception(() => Apply(world, entity, operation, value)) is null;

  private static bool Play(CommandBuffer commands, Entity entity, Operation operation, int value) {
    commands.Reset();
    switch (operation) {
      case Operation.Destroy: commands.Destroy(entity); break;
      case Operation.AddHealth: commands.Add(entity, new Health(value)); break;
      case Operation.RemoveHealth: commands.Remove<Health>(entity); break;
      case Operation.AddBody: commands.Add(entity, new Body(value)); break;
      case Operation.RemoveBody: commands.Remove<Body>(entity); break;
      case Operation.AddVoices: commands.AddBuffer(entity, Voices(value % 6)); break;
      case Operation.RemoveVoices: commands.Remove<Voice>(entity); break;
      default: throw new ArgumentOutOfRangeException(nameof(operation));
    }

    return commands.Playback().Succeeded;
  }

  private static void AssertMatches(World world, Dictionary<Entity, Row> model, List<Entity> handles) {
    world.ValidateInvariants();
    var destroyed = (uint)model.Values.Count(static row => row.IsDestroyed);
    Assert.Equal((uint)model.Count - destroyed, world.EntityCount);
    Assert.Equal(destroyed, world.GetStatistics().AwaitingCleanupCount);
    using var read = world.Read();
    foreach (var entity in handles) {
      var row = model.GetValueOrDefault(entity);
      Assert.Equal(row is { IsDestroyed: false }, world.Exists(entity));
      Assert.Equal(row is { IsDestroyed: true }, world.IsAwaitingCleanup(entity));
      if (row is null) {
        continue;
      }

      Assert.Equal(row.Health, read.Has<Health>(entity) ? read.Get<Health>(entity).Value : null);
      Assert.Equal(row.Body, read.Has<Body>(entity) ? read.Get<Body>(entity).Handle : null);
      Assert.Equal(row.Voices, read.Has<Voice>(entity) ? read.GetBuffer<Voice>(entity).Length : null);
    }
  }

  private enum Operation {
    Destroy,
    AddHealth,
    RemoveHealth,
    AddBody,
    RemoveBody,
    AddVoices,
    RemoveVoices
  }

  private sealed class Row {
    internal bool IsDestroyed { get; set; }
    internal int? Health { get; set; }
    internal int? Body { get; set; }
    internal int? Voices { get; set; }
  }
}

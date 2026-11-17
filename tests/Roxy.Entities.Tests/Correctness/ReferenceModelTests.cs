// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Roxy.Entities.Tests.Fixtures;

namespace Roxy.Entities.Tests.Correctness;

public sealed class ReferenceModelTests {
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void Reference_model_validates_presence_before_mutating_rows(bool populated) {
    var model = new ReferenceWorld();
    var entity = new Entity(1, 2, 3);
    model.Create(entity);
    if (populated) {
      model.AddPosition(entity, new Vector3(1, 2, 3));
      model.AddVelocity(entity, new Vector3(4, 5, 6));
      model.AddHealth(entity, 73);
      model.AddPlayer(entity);
    }

    var row = model.Entities[entity];
    Action[] invalid = populated
      ? [
        () => model.AddPosition(entity, new Vector3(99)), () => model.AddVelocity(entity, new Vector3(99)),
        () => model.AddHealth(entity, 99), () => model.AddPlayer(entity)
      ]
      : [
        () => model.RemovePosition(entity), () => model.SetPosition(entity, new Vector3(99)),
        () => model.RemoveVelocity(entity), () => model.RemoveHealth(entity),
        () => model.SetHealth(entity, 99), () => model.RemovePlayer(entity)
      ];
    foreach (var operation in invalid) Assert.Throws<InvalidOperationException>(operation);
    Assert.Throws<InvalidOperationException>(() => model.Create(entity));
    Assert.Single(model.Entities);
    Assert.Same(row, model.Entities[entity]);
    Assert.Equal(populated, row.HasPosition);
    Assert.Equal(populated, row.HasVelocity);
    Assert.Equal(populated, row.HasHealth);
    Assert.Equal(populated, row.HasPlayer);
    Assert.Equal(populated ? new Vector3(1, 2, 3) : default, row.Position);
    Assert.Equal(populated ? new Vector3(4, 5, 6) : default, row.Velocity);
    Assert.Equal(populated ? 73 : 0, row.Health);

    model.Destroy(entity);
    Assert.Empty(model.Entities);
    foreach (var kind in Enum.GetValues<Operation>())
      if (kind != Operation.Create) {
        Assert.Throws<InvalidOperationException>(() => ApplyModel(model, kind, entity, new Vector3(99), 99));
      }

    Assert.Empty(model.Entities);
  }

  [Theory]
  [InlineData(1)]
  [InlineData(17)]
  [InlineData(4109)]
  [SuppressMessage("ReSharper", "AccessToDisposedClosure",
    Justification =
      "Record.Exception invokes the action synchronously before the surrounding using disposes the World.")]
  public void Seeded_operations_match_independent_managed_model(int seed) {
    var allocator = new TrackingNativeAllocator();
    var trace = new List<string>();
    var step = 0;
    try {
      using var world = CreateRuntime().CreateWorld(allocator);
      var model = new ReferenceWorld();
      var random = new Random(seed);
      var live = new List<Entity>();
      var stale = new List<Entity>();
      Entity last = default;
      for (; step < 3000; step++) {
        var kind = ChooseOperation(random, step, live.Count);
        var entity = step < 9 ? last : ChooseEntity(random, live, stale);
        var vector = new Vector3(random.Next(-1024, 1025), random.Next(-1024, 1025), random.Next(-1024, 1025));
        var health = random.Next(-10000, 10001);
        if (kind == Operation.Create) {
          trace.Add($"{step}: Create");
          entity = world.Create();
          trace.Add($"  => {entity.WorldId}/{entity.Index}/{entity.Generation}");
          model.Create(entity);
          live.Add(entity);
          last = entity;
        }
        else {
          trace.Add(
            $"{step}: {kind} {entity.WorldId}/{entity.Index}/{entity.Generation} vector={vector} health={health}");
          Type? expected = null;
          try {
            ApplyModel(model, kind, entity, vector, health);
          }
          catch (InvalidOperationException) {
            expected = typeof(InvalidOperationException);
          }

          var actual = Record.Exception(() => ApplyWorld(world, kind, entity, vector, health));
          Assert.Equal(expected, actual?.GetType());
          if (kind == Operation.Destroy &&
              expected is null) {
            Assert.True(live.Remove(entity));
            stale.Add(entity);
          }
        }

        world.ValidateInvariants();
        Assert.Equal(model.Entities.ContainsKey(entity), world.Exists(entity));
        AssertMatches(world, model);
      }

      foreach (var entity in stale) Assert.False(world.Exists(entity));
    }
    catch (Exception exception) {
      Assert.Fail($"Seed={seed}, step={step}\n{string.Join('\n', trace)}\n{exception}");
    }
    finally {
      Assert.Equal(0, allocator.ActiveBlocks);
      Assert.Equal(allocator.AllocateCalls, allocator.FreeCalls);
    }
  }

  private static Operation ChooseOperation(Random random, int step, int liveCount) {
    var kind = (Operation)random.Next(12);
    if (random.Next(4) == 0) {
      kind = Operation.Create;
    }

    // Guarantee duplicate, absent and stale attempts before the random suffix.
    kind = step switch {
      0 or 8 => Operation.Create,
      1 or 2 => Operation.AddPosition,
      3 => Operation.RemoveVelocity,
      4 => Operation.SetHealth,
      5 or 6 => Operation.Destroy,
      7 => Operation.AddHealth,
      var _ => kind
    };
    return kind == Operation.Create && liveCount == 512 ? Operation.Destroy : kind;
  }

  private static Entity ChooseEntity(Random random, List<Entity> live, List<Entity> stale) {
    if (stale.Count != 0 &&
        random.Next(5) == 0) {
      return stale[random.Next(stale.Count)];
    }

    return live.Count == 0 ? default : live[random.Next(live.Count)];
  }

  private static void AssertMatches(World world, ReferenceWorld model) {
    Assert.Equal((uint)model.Entities.Count, world.EntityCount);
    using var read = world.Read();
    foreach (var (entity, row) in model.Entities) {
      Assert.True(world.Exists(entity));
      Assert.Equal(row.HasPosition, read.Has<Position>(entity));
      Assert.Equal(row.HasVelocity, read.Has<Velocity>(entity));
      Assert.Equal(row.HasHealth, read.Has<Health>(entity));
      Assert.Equal(row.HasPlayer, read.Has<Player>(entity));
      if (row.HasPosition) {
        Assert.Equal(row.Position, read.Get<Position>(entity).Value);
      }

      if (row.HasVelocity) {
        Assert.Equal(row.Velocity, read.Get<Velocity>(entity).Value);
      }

      if (row.HasHealth) {
        Assert.Equal(row.Health, read.Get<Health>(entity).Value);
      }
    }
  }

  private static void ApplyModel(ReferenceWorld model, Operation kind, Entity entity, Vector3 vector, int health) {
    switch (kind) {
      case Operation.Destroy: model.Destroy(entity); break;
      case Operation.AddPosition: model.AddPosition(entity, vector); break;
      case Operation.RemovePosition: model.RemovePosition(entity); break;
      case Operation.SetPosition: model.SetPosition(entity, vector); break;
      case Operation.AddVelocity: model.AddVelocity(entity, vector); break;
      case Operation.RemoveVelocity: model.RemoveVelocity(entity); break;
      case Operation.AddHealth: model.AddHealth(entity, health); break;
      case Operation.RemoveHealth: model.RemoveHealth(entity); break;
      case Operation.SetHealth: model.SetHealth(entity, health); break;
      case Operation.AddPlayer: model.AddPlayer(entity); break;
      case Operation.RemovePlayer: model.RemovePlayer(entity); break;
      default: throw new ArgumentOutOfRangeException(nameof(kind));
    }
  }

  private static void ApplyWorld(World world, Operation kind, Entity entity, Vector3 vector, int health) {
    switch (kind) {
      case Operation.Destroy: world.Destroy(entity); break;
      case Operation.AddPosition: world.Add(entity, new Position(vector)); break;
      case Operation.RemovePosition: world.Remove<Position>(entity); break;
      case Operation.SetPosition:
      {
        using var write = world.Write();
        write.Set(entity, new Position(vector));
        break;
      }
      case Operation.AddVelocity: world.Add(entity, new Velocity(vector)); break;
      case Operation.RemoveVelocity: world.Remove<Velocity>(entity); break;
      case Operation.AddHealth: world.Add(entity, new Health(health)); break;
      case Operation.RemoveHealth: world.Remove<Health>(entity); break;
      case Operation.SetHealth:
      {
        using var write = world.Write();
        write.Set(entity, new Health(health));
        break;
      }
      case Operation.AddPlayer: world.Add<Player>(entity); break;
      case Operation.RemovePlayer: world.Remove<Player>(entity); break;
      default: throw new ArgumentOutOfRangeException(nameof(kind));
    }
  }

  private enum Operation {
    Create,
    Destroy,
    AddPosition,
    RemovePosition,
    SetPosition,
    AddVelocity,
    RemoveVelocity,
    AddHealth,
    RemoveHealth,
    SetHealth,
    AddPlayer,
    RemovePlayer
  }
}

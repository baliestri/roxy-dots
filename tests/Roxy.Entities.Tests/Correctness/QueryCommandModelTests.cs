// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Numerics;
using System.Runtime.InteropServices;
using Roxy.Entities.Commands;

namespace Roxy.Entities.Tests.Correctness;

public sealed class QueryCommandModelTests {
  private const int ACTIONS = 2000;

  [Theory]
  [InlineData(17)]
  [InlineData(271)]
  [InlineData(4099)]
  public void Queries_and_commands_match_an_independent_logical_model(int seed) {
    var random = new Random(seed);
    using var world = CreateRuntime().CreateWorld();
    using var commands = world.CreateCommandBuffer();
    var model = new Dictionary<Entity, ModelState>();
    var handles = new List<Entity>();
    var queries = new List<(PreparedQuery Query, bool Writes, Func<ModelState, bool> Selects)>();
    var pending = new Queue<(Func<World, PreparedQuery> Prepare, bool Writes, Func<ModelState, bool> Selects)>([
      (static w => w.Query().Read<Position>().Prepare(), false, static state => state.Position.HasValue),
      (static w => w.Query().Read<Position>().Write<Velocity>().Prepare(), true,
        static state => state is { Position: not null, Velocity: not null }),
      (static w => w.Query().All<Health>().None<Player>().Prepare(), false,
        static state => state is { Health: not null, Player: false }),
      (static w => w.Query().Any<Velocity>().Any<Player>().Prepare(), false,
        static state => state.Velocity.HasValue || state.Player),
      (static w => w.Query().Read<Health>().All<Player>().Prepare(), false,
        static state => state is { Health: not null, Player: true }),
      (static w => w.Query().Prepare(), false, static _ => true)
    ]);
    // Half of the queries exist before any archetype; the rest are prepared mid-run over existing archetypes.
    for (var index = 0; index < 3; index++) PrepareNext(world, pending, queries);
    var flow = world.Query().Read<Position>().Write<Velocity>().Prepare();
    var outcomes = new int[Enum.GetValues<PlaybackError>().Length];

    for (var action = 0; action < ACTIONS; action++) {
      if (action is 500 or 1000 or 1500) {
        PrepareNext(world, pending, queries);
      }

      var context = $"seed {seed}, action {action}";
      var playedBatch = RunAction(random, world, flow, commands, model, handles, outcomes, context);
      if (playedBatch || action % 100 == 99) {
        AssertMatches(world, model, handles, queries, context);
      }
    }

    Assert.Empty(pending);
    AssertMatches(world, model, handles, queries, $"seed {seed}, final");
    // The run must exercise success and every semantic failure the generator can produce, not pass vacuously.
    foreach (var outcome in new[] {
               PlaybackError.None, PlaybackError.EntityNotAlive, PlaybackError.ComponentAlreadyPresent,
               PlaybackError.ComponentAbsent
             })
      Assert.True(outcomes[(int)outcome] > 0, $"seed {seed}: no batch ended with {outcome}");
  }

  // Returns true when the action played a command batch, so the caller compares the full state right away.
  private static bool RunAction(Random random, World world, PreparedQuery flow, CommandBuffer commands,
    Dictionary<Entity, ModelState> model, List<Entity> handles, int[] outcomes, string context) {
    var roll = random.Next(100);
    if (roll < 15 ||
        model.Count < 4) {
      var entity = world.Create();
      model.Add(entity, default);
      handles.Add(entity);
    }
    else if (roll < 18) {
      var source = PickAlive(random, model);
      var entity = world.Clone(source);
      model.Add(entity, model[source]);
      handles.Add(entity);
    }
    else if (roll < 25) {
      var entity = PickAlive(random, model);
      world.Destroy(entity);
      model.Remove(entity);
    }
    else if (roll < 40) {
      AddImmediate(random, world, model);
    }
    else if (roll < 50) {
      RemoveImmediate(random, world, model);
    }
    else if (roll < 56) {
      AdvanceVelocities(flow, model);
    }
    else if (roll < 62) {
      WriteHealth(random, world, model);
    }
    else if (roll < 67) {
      ChangeSelected(random, world, model);
      return true;
    }
    else {
      outcomes[(int)RunBatch(random, commands, model, handles, context)]++;
      return true;
    }

    return false;
  }

  private static void PrepareNext(World world,
    Queue<(Func<World, PreparedQuery> Prepare, bool Writes, Func<ModelState, bool> Selects)> pending,
    List<(PreparedQuery Query, bool Writes, Func<ModelState, bool> Selects)> queries) {
    var (prepare, writes, selects) = pending.Dequeue();
    queries.Add((prepare(world), writes, selects));
  }

  private static Entity PickAlive(Random random, Dictionary<Entity, ModelState> model)
    => model.Keys.ElementAt(random.Next(model.Count));

  private static void AddImmediate(Random random, World world, Dictionary<Entity, ModelState> model) {
    var entity = PickAlive(random, model);
    var state = model[entity];
    var vector = RandomVector(random);
    var health = random.Next(-50, 50);
    switch ((ModelComponent)random.Next(4)) {
      case ModelComponent.Position when !state.Position.HasValue:
        world.Add(entity, new Position(vector));
        model[entity] = state with { Position = vector };
        break;
      case ModelComponent.Velocity when !state.Velocity.HasValue:
        world.Add<Velocity>(entity);
        model[entity] = state with { Velocity = Vector3.Zero };
        break;
      case ModelComponent.Health when !state.Health.HasValue:
        world.Add(entity, new Health(health));
        model[entity] = state with { Health = health };
        break;
      case ModelComponent.Player when !state.Player:
        world.Add<Player>(entity);
        model[entity] = state with { Player = true };
        break;
    }
  }

  private static void RemoveImmediate(Random random, World world, Dictionary<Entity, ModelState> model) {
    var entity = PickAlive(random, model);
    var state = model[entity];
    switch ((ModelComponent)random.Next(4)) {
      case ModelComponent.Position when state.Position.HasValue:
        world.Remove<Position>(entity);
        model[entity] = state with { Position = null };
        break;
      case ModelComponent.Velocity when state.Velocity.HasValue:
        world.Remove<Velocity>(entity);
        model[entity] = state with { Velocity = null };
        break;
      case ModelComponent.Health when state.Health.HasValue:
        world.Remove<Health>(entity);
        model[entity] = state with { Health = null };
        break;
      case ModelComponent.Player when state.Player:
        world.Remove<Player>(entity);
        model[entity] = state with { Player = false };
        break;
    }
  }

  // The whole selection at once, by queries that select only what the change accepts.
  private static void ChangeSelected(Random random, World world, Dictionary<Entity, ModelState> model) {
    var vector = RandomVector(random);
    switch (random.Next(6)) {
      case 0:
        Expect(static state => state is { Position: not null, Velocity: null },
          state => state with { Velocity = vector });
        world.Add(world.Query().All<Position>().None<Velocity>().Prepare(), new Velocity(vector));
        break;
      case 1:
        Expect(static state => state is { Player: false, Health: not null },
          static state => state with { Player = true });
        world.Add<Player>(world.Query().All<Health>().None<Player>().Prepare());
        break;
      case 2:
        Expect(static state => state.Velocity.HasValue, static state => state with { Velocity = null });
        world.Remove<Velocity>(world.Query().Read<Velocity>().Prepare());
        break;
      case 3:
        Expect(static state => state is { Player: true, Position: null },
          static state => state with { Player = false });
        world.Remove<Player>(world.Query().All<Player>().None<Position>().Prepare());
        break;
      case 4:
        Expect(static state => state.Health is null && (state.Position.HasValue || state.Player),
          static state => state with { Health = 0 });
        world.Add<Health>(world.Query().Any<Position>().Any<Player>().None<Health>().Prepare());
        break;
      default:
        Expect(static state => state is { Position: not null, Velocity: not null, Health: not null, Player: true },
          null);
        world.Destroy(world.Query().All<Position>().All<Velocity>().All<Health>().All<Player>().Prepare());
        break;
    }

    void Expect(Predicate<ModelState> selects, Func<ModelState, ModelState>? change) {
      foreach (var (entity, state) in model.ToArray()) {
        if (!selects(state)) {
          continue;
        }

        if (change is null) {
          model.Remove(entity);
        }
        else {
          model[entity] = change(state);
        }
      }
    }
  }

  private static void AdvanceVelocities(PreparedQuery flow, Dictionary<Entity, ModelState> model) {
    using var scope = flow.Write();
    foreach (var chunk in scope) {
      var entities = chunk.Entities;
      var positions = chunk.Read<Position>();
      var velocities = chunk.Write<Velocity>();
      for (var row = 0; row < entities.Length; row++) {
        velocities[row].Value += positions[row].Value;
        var state = model[entities[row]];
        model[entities[row]] = state with { Velocity = state.Velocity!.Value + state.Position!.Value };
      }
    }
  }

  private static void WriteHealth(Random random, World world, Dictionary<Entity, ModelState> model) {
    var entity = PickAlive(random, model);
    var state = model[entity];
    if (!state.Health.HasValue) {
      return;
    }

    var value = random.Next(-50, 50);
    using (var write = world.Write()) {
      write.Get<Health>(entity).Value = value;
    }

    model[entity] = state with { Health = value };
  }

  private static PlaybackError RunBatch(Random random, CommandBuffer commands, Dictionary<Entity, ModelState> model,
    List<Entity> handles, string context) {
    commands.Reset();
    var count = random.Next(1, 7);
    var expected = new PlaybackResult(count, -1, PlaybackError.None);
    var faulted = false;
    for (var index = 0; index < count; index++) {
      var command = NextCommand(random, model, handles);
      Record(commands, command);
      if (faulted) {
        continue;
      }

      var error = ApplyModel(model, command);
      if (error != PlaybackError.None) {
        expected = new PlaybackResult(index, index, error);
        faulted = true;
      }
    }

    Assert.True(expected == commands.Playback(), $"{context}: expected {expected}, got {commands.LastResult}");
    Assert.Equal(faulted ? CommandBufferState.Faulted : CommandBufferState.Completed, commands.State);
    return expected.Error;
  }

  private static ModelCommand NextCommand(Random random, Dictionary<Entity, ModelState> model, List<Entity> handles) {
    // Most commands target live entities; the rest reuse any handle ever issued, including dead and stale ones.
    var entity = random.Next(5) == 0 || model.Count == 0
      ? handles[random.Next(handles.Count)]
      : PickAlive(random, model);
    CommandKind[] kinds = [
      CommandKind.AddDefault, CommandKind.AddValue, CommandKind.Remove, CommandKind.Set, CommandKind.Destroy
    ];
    var kind = kinds[random.Next(kinds.Length)];
    var component = (ModelComponent)random.Next(4);
    if (kind is CommandKind.AddValue or CommandKind.Set &&
        component == ModelComponent.Player) {
      component = (ModelComponent)random.Next(3);
    }

    return new ModelCommand(kind, entity, component, RandomVector(random), random.Next(-50, 50));
  }

  private static void Record(CommandBuffer commands, ModelCommand command) {
    var entity = command.Entity;
    switch (command.Kind, command.Component) {
      case (CommandKind.Destroy, var _):
        commands.Destroy(entity);
        break;
      case (CommandKind.AddDefault, ModelComponent.Position):
        commands.Add<Position>(entity);
        break;
      case (CommandKind.AddDefault, ModelComponent.Velocity):
        commands.Add<Velocity>(entity);
        break;
      case (CommandKind.AddDefault, ModelComponent.Health):
        commands.Add<Health>(entity);
        break;
      case (CommandKind.AddDefault, ModelComponent.Player):
        commands.Add<Player>(entity);
        break;
      case (CommandKind.AddValue, ModelComponent.Position):
        commands.Add(entity, new Position(command.VectorValue));
        break;
      case (CommandKind.AddValue, ModelComponent.Velocity):
        commands.Add(entity, new Velocity(command.VectorValue));
        break;
      case (CommandKind.AddValue, ModelComponent.Health):
        commands.Add(entity, new Health(command.HealthValue));
        break;
      case (CommandKind.Remove, ModelComponent.Position):
        commands.Remove<Position>(entity);
        break;
      case (CommandKind.Remove, ModelComponent.Velocity):
        commands.Remove<Velocity>(entity);
        break;
      case (CommandKind.Remove, ModelComponent.Health):
        commands.Remove<Health>(entity);
        break;
      case (CommandKind.Remove, ModelComponent.Player):
        commands.Remove<Player>(entity);
        break;
      case (CommandKind.Set, ModelComponent.Position):
        commands.Set(entity, new Position(command.VectorValue));
        break;
      case (CommandKind.Set, ModelComponent.Velocity):
        commands.Set(entity, new Velocity(command.VectorValue));
        break;
      case (CommandKind.Set, ModelComponent.Health):
        commands.Set(entity, new Health(command.HealthValue));
        break;
      default:
        throw new InvalidOperationException("The generator produced an unsupported command.");
    }
  }

  private static PlaybackError ApplyModel(Dictionary<Entity, ModelState> model, ModelCommand command) {
    if (!model.TryGetValue(command.Entity, out var state)) {
      return PlaybackError.EntityNotAlive;
    }

    if (command.Kind == CommandKind.Destroy) {
      model.Remove(command.Entity);
      return PlaybackError.None;
    }

    var present = command.Component switch {
      ModelComponent.Position => state.Position.HasValue,
      ModelComponent.Velocity => state.Velocity.HasValue,
      ModelComponent.Health => state.Health.HasValue,
      ModelComponent.Player => state.Player,
      var _ => throw new InvalidOperationException("Invalid model component.")
    };
    if (command.Kind is CommandKind.AddDefault or CommandKind.AddValue) {
      if (present) {
        return PlaybackError.ComponentAlreadyPresent;
      }
    }
    else if (!present) {
      return PlaybackError.ComponentAbsent;
    }

    var removing = command.Kind == CommandKind.Remove;
    var supplied = command.Kind is CommandKind.AddValue or CommandKind.Set;
    Vector3? vector = removing ? null : supplied ? command.VectorValue : Vector3.Zero;
    int? health = removing ? null : supplied ? command.HealthValue : 0;
    model[command.Entity] = command.Component switch {
      ModelComponent.Position => state with { Position = vector },
      ModelComponent.Velocity => state with { Velocity = vector },
      ModelComponent.Health => state with { Health = health },
      ModelComponent.Player => state with { Player = !removing },
      var _ => throw new InvalidOperationException("Invalid model component.")
    };
    return PlaybackError.None;
  }

  private static void AssertMatches(World world, Dictionary<Entity, ModelState> model, List<Entity> handles,
    List<(PreparedQuery Query, bool Writes, Func<ModelState, bool> Selects)> queries, string context) {
    Assert.Equal((uint)model.Count, world.EntityCount);
    foreach (var handle in handles) Assert.Equal(model.ContainsKey(handle), world.Exists(handle));
    using (var read = world.Read()) {
      foreach (var (entity, state) in model) {
        var where = $"{context}, entity {entity.Index}v{entity.Generation}";
        Assert.True(read.Has<Position>(entity) == state.Position.HasValue, $"{where}: Position presence");
        if (state.Position.HasValue) {
          Assert.True(read.Get<Position>(entity).Value == state.Position.Value, $"{where}: Position value");
        }

        Assert.True(read.Has<Velocity>(entity) == state.Velocity.HasValue, $"{where}: Velocity presence");
        if (state.Velocity.HasValue) {
          Assert.True(read.Get<Velocity>(entity).Value == state.Velocity.Value, $"{where}: Velocity value");
        }

        Assert.True(read.Has<Health>(entity) == state.Health.HasValue, $"{where}: Health presence");
        if (state.Health.HasValue) {
          Assert.True(read.Get<Health>(entity).Value == state.Health.Value, $"{where}: Health value");
        }

        Assert.True(read.Has<Player>(entity) == state.Player, $"{where}: Player presence");
      }
    }

    foreach (var (query, writes, selects) in queries) {
      var expected = model.Where(pair => selects(pair.Value)).Select(pair => pair.Key).ToHashSet();
      var actual = writes ? CollectWrite(query) : CollectRead(query);
      Assert.True(expected.SetEquals(actual), $"{context}: query selected {actual.Count}, model {expected.Count}");
    }

    world.ValidateInvariants();
  }

  private static HashSet<Entity> CollectRead(PreparedQuery query) {
    var result = new HashSet<Entity>();
    using var scope = query.Read();
    foreach (var chunk in scope) {
      foreach (var entity in chunk.Entities) Assert.True(result.Add(entity), "A query returned an entity twice.");
    }

    return result;
  }

  private static HashSet<Entity> CollectWrite(PreparedQuery query) {
    var result = new HashSet<Entity>();
    using var scope = query.Write();
    foreach (var chunk in scope) {
      foreach (var entity in chunk.Entities) Assert.True(result.Add(entity), "A query returned an entity twice.");
    }

    return result;
  }

  private static Vector3 RandomVector(Random random)
    => new(random.Next(-100, 100), random.Next(-100, 100), random.Next(-100, 100));

  private enum ModelComponent {
    Position,
    Velocity,
    Health,
    Player
  }

  [StructLayout(LayoutKind.Sequential)]
  private readonly record struct ModelState(Vector3? Position, Vector3? Velocity, int? Health, bool Player);

  [StructLayout(LayoutKind.Sequential)]
  private readonly record struct ModelCommand(
    CommandKind Kind,
    Entity Entity,
    ModelComponent Component,
    Vector3 VectorValue,
    int HealthValue);
}

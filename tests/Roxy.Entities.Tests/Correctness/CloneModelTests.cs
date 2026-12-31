// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Tests.Cloning;
using static Roxy.Entities.Tests.Fixtures.CleanupComponents;
using static Roxy.Entities.Tests.Fixtures.CloneComponents;
using static Roxy.Entities.Tests.Fixtures.EnableableComponents;
using static Roxy.Entities.Tests.Fixtures.ReferenceComponents;
using static Roxy.Entities.Tests.Fixtures.TestBuffers;

namespace Roxy.Entities.Tests.Correctness;

/// <summary>Random groups that change, are cloned, and are destroyed, next to a model made of ordinary objects.</summary>
public sealed class CloneModelTests {
  private const int ACTIONS = 1500;
  private const int MAX_ENTITIES = 400;

  [Theory]
  [InlineData(3)]
  [InlineData(41)]
  [InlineData(977)]
  [InlineData(5003)]
  public void Clones_match_a_model(int seed) {
    var random = new Random(seed);
    using var fixture = new CloneWorld();
    using var commands = fixture.World.CreateCommandBuffer();
    var model = new Dictionary<Entity, Row>();
    var (largest, shared) = (0, 0);
    for (var action = 0; action < ACTIONS; action++) {
      var roll = random.Next(10);
      if (model.Count < 5 ||
          roll < 2) {
        model.Add(fixture.World.Create(), new Row());
      }
      else if (roll == 2 ||
               model.Count > MAX_ENTITIES) {
        Destroy(fixture, model, Pick(random, model));
      }
      else if (roll < 8) {
        Change(random, fixture, model, Pick(random, model), action);
      }
      else {
        var source = Pick(random, model);
        var members = FindGroup(model, source);
        largest = Math.Max(largest, members.Count);
        shared += members.Count > 1 ? 1 : 0;
        if (members.Count * 3 + model.Count > 3 * MAX_ENTITIES) {
          continue;
        }

        foreach (var root in Clone(random, fixture, commands, source)) AddCopies(fixture, model, members, root);
      }

      if (action % 25 == 0) {
        AssertMatches(fixture, model, $"seed {seed}, action {action}");
      }
    }

    AssertMatches(fixture, model, $"seed {seed}, final");
    // The run must have cloned real groups, not only single entities.
    Assert.True(largest > 5, $"seed {seed}: the largest group had {largest} members.");
    Assert.True(shared > 20, $"seed {seed}: only {shared} groups were cloned.");
  }

  private static List<Entity> Clone(Random random, CloneWorld fixture, CommandBuffer commands, Entity source) {
    switch (random.Next(3)) {
      case 0:
        return [fixture.World.Clone(source)];
      case 1:
        var roots = new List<Entity>();
        using (var scope = fixture.World.CloneMany(source, random.Next(4))) {
          foreach (var chunk in scope) roots.AddRange(chunk.Entities);
        }

        return roots;
      default:
        commands.Reset();
        var first = commands.Clone(source);
        var second = commands.Clone(first);
        Assert.True(commands.Playback().Succeeded);
        return [commands.Resolve(first), commands.Resolve(second)];
    }
  }

  // The order in which the World finds them does not matter: the copies are matched by following the same links.
  private static List<Entity> FindGroup(Dictionary<Entity, Row> model, Entity source) {
    var members = new List<Entity> { source };
    for (var index = 0; index < members.Count; index++)
      foreach (var linked in model[members[index]].Links)
        if (model.ContainsKey(linked) &&
            !members.Contains(linked)) {
          members.Add(linked);
        }

    return members;
  }

  private static void AddCopies(CloneWorld fixture, Dictionary<Entity, Row> model, List<Entity> members, Entity root) {
    // The handles of a copy are in the same places as the ones of its member.
    var copies = new Dictionary<Entity, Entity> { [members[0]] = root };
    var pending = new Queue<Entity>([members[0]]);
    while (pending.TryDequeue(out var member)) {
      var row = model[member];
      var copy = copies[member];
      if (row.Tank is { } tank) {
        Match(tank, fixture.Get<Tank>(copy).Turret);
      }

      var wheels = row.Wheels is null ? [] : fixture.GetBuffer<Wheel>(copy);
      for (var index = 0; index < wheels.Length; index++) Match(row.Wheels![index], wheels[index].Value);
    }

    Assert.Equal(members.Count, copies.Count);
    Assert.Equal(members.Count, copies.Values.Distinct().Count());
    foreach (var (member, copy) in copies) {
      Assert.False(model.ContainsKey(copy));
      model.Add(copy, model[member].Copy(entity => copies.GetValueOrDefault(entity, entity)));
    }

    return;

    void Match(Entity member, Entity copied) {
      if (!model.ContainsKey(member)) {
        Assert.Equal(member, copied);
      }
      else if (copies.TryGetValue(member, out var known)) {
        Assert.Equal(known, copied);
      }
      else {
        copies.Add(member, copied);
        pending.Enqueue(member);
      }
    }
  }

  private static Entity Pick(Random random, Dictionary<Entity, Row> model)
    => model.Keys.ElementAt(random.Next(model.Count));

  private static void Destroy(CloneWorld fixture, Dictionary<Entity, Row> model, Entity entity) {
    fixture.World.Destroy(entity);
    model.Remove(entity);
  }

  private static void Change(Random random, CloneWorld fixture, Dictionary<Entity, Row> model, Entity entity,
    int value) {
    var world = fixture.World;
    var row = model[entity];
    var target = Pick(random, model);
    switch (random.Next(9)) {
      case 0 when row.Health is null:
        world.Add(entity, new Health(value));
        row.Health = value;
        break;
      case 1 when row.Health is not null:
        world.Remove<Health>(entity);
        row.Health = null;
        break;
      case 2 when row.Stunned is null:
        world.Add(entity, new Stunned(value));
        fixture.SetEnabled<Stunned>(entity, value % 2 == 0);
        row.Stunned = value % 2 == 0;
        break;
      case 3 when row.Tank is null:
        world.Add(entity, new Tank(target, value));
        row.Tank = target;
        break;
      case 4 when row.Wheels is null:
        row.Wheels = [.. Enumerable.Range(0, random.Next(5)).Select(_ => Pick(random, model))];
        world.AddBuffer(entity, [.. row.Wheels.Select(static wheel => new Wheel(wheel))]);
        break;
      case 5 when row.Wheels is not null:
        world.Remove<Wheel>(entity);
        row.Wheels = null;
        break;
      case 6 when row.Pair is null:
        world.Add(entity, new Pair(target, value, entity));
        row.Pair = (target, entity);
        break;
      case 7 when row.Items is null:
        row.Items = random.Next(9);
        world.AddBuffer(entity, Items(row.Items.Value, value));
        row.FirstItem = value;
        break;
      case 8 when row.Body is null:
        // It stays in the World after the entity is destroyed, and the model then knows nothing about it.
        world.Add(entity, new Body(value));
        row.Body = value;
        break;
    }
  }

  private static void AssertMatches(CloneWorld fixture, Dictionary<Entity, Row> model, string context) {
    fixture.World.ValidateInvariants();
    Assert.Equal((uint)model.Count, fixture.World.EntityCount);
    using var read = fixture.World.Read();
    foreach (var (entity, row) in model) {
      Assert.True(fixture.World.Exists(entity), context);
      Assert.Equal(row.Health, read.Has<Health>(entity) ? read.Get<Health>(entity).Value : null);
      Assert.Equal(row.Stunned, read.Has<Stunned>(entity) ? read.IsEnabled<Stunned>(entity) : null);
      Assert.Equal(row.Tank, read.Has<Tank>(entity) ? read.Get<Tank>(entity).Turret : null);
      Assert.Equal(row.Body, read.Has<Body>(entity) ? read.Get<Body>(entity).Handle : null);
      Assert.Equal(row.Pair,
        read.Has<Pair>(entity) ? (read.Get<Pair>(entity).First, read.Get<Pair>(entity).Second) : null);
      Assert.Equal(row.Wheels?.Select(static wheel => new Wheel(wheel)),
        read.Has<Wheel>(entity) ? read.GetBuffer<Wheel>(entity).AsReadOnlySpan().ToArray() : null);
      Assert.Equal(row.Items is { } count ? Items(count, row.FirstItem) : null,
        read.Has<Item>(entity) ? read.GetBuffer<Item>(entity).AsReadOnlySpan().ToArray() : null);
    }
  }

  private sealed class Row {
    internal int? Health { get; set; }
    internal bool? Stunned { get; set; }
    internal Entity? Tank { get; set; }
    internal Entity[]? Wheels { get; set; }
    internal (Entity First, Entity Second)? Pair { get; set; }
    internal int? Items { get; set; }
    internal int FirstItem { get; set; }
    internal int? Body { get; set; }

    internal IEnumerable<Entity> Links => (Wheels ?? []).Concat(Tank is { } tank ? [tank] : []);

    internal Row Copy(Func<Entity, Entity> map)
      => new() {
        Health = Health,
        Stunned = Stunned,
        Tank = Tank is { } tank ? map(tank) : null,
        Wheels = Wheels?.Select(map).ToArray(),
        Pair = Pair is { } pair ? (map(pair.First), map(pair.Second)) : null,
        Items = Items,
        FirstItem = FirstItem
      };
  }
}

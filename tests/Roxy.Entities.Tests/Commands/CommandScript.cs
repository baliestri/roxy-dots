// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.InteropServices;
using Roxy.Entities.Commands;
using Roxy.Entities.Registration;
using static Roxy.Entities.Tests.Fixtures.EnableableComponents;

namespace Roxy.Entities.Tests.Commands;

/// <summary>
///   Commands on a few entities they create, played back together or one buffer per command. The second way never has
///   a component next to the creation it belongs to, so it is the reference for the first.
/// </summary>
internal sealed class CommandScript {
  private const int ENTITIES = 3;
  private readonly ComponentTypeId _health;
  private readonly ComponentTypeId _player;
  private readonly ComponentTypeId _stunned;
  private readonly ComponentTypeId _visible;

  internal CommandScript(Runtime runtime) {
    _health = runtime.Components.Resolve<Health>().Id;
    _player = runtime.Components.Resolve<Player>().Id;
    _stunned = runtime.Components.Resolve<Stunned>().Id;
    _visible = runtime.Components.Resolve<Visible>().Id;
  }

  /// <summary>One entity that gets a value, a component set to zero bytes, and a tag.</summary>
  internal Step[] Spawn
    => [
      new(CommandKind.Create, 0, default),
      new(CommandKind.AddValue, 0, _health, 5),
      new(CommandKind.AddDefault, 0, _stunned),
      new(CommandKind.AddDefault, 0, _player)
    ];

  /// <summary>
  ///   Creates every entity and mostly adds components to it right away, with some other commands and earlier targets
  ///   in between. Many scripts fail somewhere, which is part of what they compare.
  /// </summary>
  internal Step[] Generate(Random random) {
    var steps = new List<Step>();
    for (var entity = 0; entity < ENTITIES; entity++) {
      steps.Add(new Step(CommandKind.Create, entity, default));
      for (var left = random.Next(7); left > 0; left--)
        steps.Add(Next(random, random.Next(8) == 0 ? random.Next(entity + 1) : entity));
    }

    return [.. steps];
  }

  internal static Outcome PlayTogether(World world, Step[] steps) {
    using var commands = world.CreateCommandBuffer();
    var created = new DeferredEntity[ENTITIES];
    foreach (var step in steps)
      if (step.Kind == CommandKind.Create) {
        created[step.Entity] = commands.Create();
      }
      else {
        // Entities are created in order, so the position of a creation is the one of its entity.
        Record(commands, step, default, step.Entity + 1);
      }

    var result = commands.Playback();
    var entities = new Entity[ENTITIES];
    for (var index = 0; index < ENTITIES; index++) _ = commands.TryResolve(created[index], out entities[index]);
    return new Outcome(result, entities);
  }

  internal static Outcome PlayOneAtATime(World world, Step[] steps) {
    var entities = new Entity[ENTITIES];
    for (var index = 0; index < steps.Length; index++) {
      using var commands = world.CreateCommandBuffer();
      var step = steps[index];
      var created = default(DeferredEntity);
      if (step.Kind == CommandKind.Create) {
        created = commands.Create();
      }
      else {
        Record(commands, step, entities[step.Entity], 0);
      }

      var result = commands.Playback();
      if (!result.Succeeded) {
        return new Outcome(new PlaybackResult(index, index, result.Error), entities);
      }

      if (step.Kind == CommandKind.Create) {
        entities[step.Entity] = commands.Resolve(created);
      }
    }

    return new Outcome(new PlaybackResult(steps.Length, -1, PlaybackError.None), entities);
  }

  internal static void AssertSameOutcome(World expectedWorld, Outcome expected, World actualWorld, Outcome actual) {
    Assert.Equal(expected.Result, actual.Result);
    Assert.Equal(expectedWorld.EntityCount, actualWorld.EntityCount);
    Assert.Equal(expectedWorld.GetStatistics().CommandsExecuted, actualWorld.GetStatistics().CommandsExecuted);
    for (var index = 0; index < ENTITIES; index++)
      Assert.Equal(Describe(expectedWorld, expected.Entities[index]), Describe(actualWorld, actual.Entities[index]));

    expectedWorld.ValidateInvariants();
    actualWorld.ValidateInvariants();
  }

  private Step Next(Random random, int entity) {
    var value = random.Next(1, 100);
    var isTag = random.Next(2) == 0;
    var canBeDisabled = random.Next(2) == 0;
    var component = isTag ? canBeDisabled ? _visible : _player : canBeDisabled ? _stunned : _health;
    return random.Next(20) switch {
      0 => new Step(CommandKind.Remove, entity, component),
      1 => new Step(CommandKind.Destroy, entity, default),
      2 or 3 when canBeDisabled => new Step(CommandKind.Disable, entity, component),
      4 when canBeDisabled => new Step(CommandKind.Enable, entity, component),
      5 when !isTag => new Step(CommandKind.Set, entity, component, value),
      < 14 when !isTag => new Step(CommandKind.AddValue, entity, component, value),
      var _ => new Step(CommandKind.AddDefault, entity, component)
    };
  }

  // Both components with data hold four bytes, so an int stands for the value of either.
  private static void Record(CommandBuffer commands, Step step, Entity entity, int deferred) {
    var value = step.Value;
    var payload = step.Kind is CommandKind.AddValue or CommandKind.Set
      ? MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(ref value, 1))
      : [];
    commands.Storage.Append(new CommandRecord(step.Kind, entity, step.Component, 0, payload.Length) {
      Deferred = deferred
    }, payload);
  }

  // Everything that can be read from an entity, in a form a failed assertion shows whole.
  private static string Describe(World world, Entity entity) {
    var identity = $"{entity.Index}:{entity.Generation}";
    if (!world.Exists(entity)) {
      return identity + " is not alive";
    }

    using var read = world.Read();
    var health = read.Has<Health>(entity) ? $"{read.Get<Health>(entity).Value}" : "none";
    var stunned = read.Has<Stunned>(entity)
      ? $"{BitConverter.SingleToInt32Bits(read.Get<Stunned>(entity).Seconds)} {read.IsEnabled<Stunned>(entity)}"
      : "none";
    var visible = read.Has<Visible>(entity) ? $"{read.IsEnabled<Visible>(entity)}" : "none";
    return $"{identity} health={health} stunned={stunned} visible={visible} player={read.Has<Player>(entity)}";
  }

  [StructLayout(LayoutKind.Auto)]
  internal readonly record struct Step(CommandKind Kind, int Entity, ComponentTypeId Component, int Value = 0);

  internal sealed record Outcome(PlaybackResult Result, Entity[] Entities);
}

# Command buffers

A command buffer records structural changes as data and applies them later, in order. Recording is allowed
while a scope is active; playback is not. That is how a traversal, or a system, schedules changes it cannot
make itself, including the creation of entities.

Outside a traversal, a change that is the same for every entity of a query needs no buffer: hand the
[query](Queries.md#changing-every-entity) to `World.Destroy`, `Add`, `AddBuffer`, or `Remove`. It is faster than a command
for each entity, and applies to all of them or to none. A buffer cannot record such a change.

## Example

This complete `Program.cs` prepares a query, updates chunks through spans, records structural changes during
the traversal, plays them back afterwards, and then records the creation of an entity:

```csharp
using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using Roxy.Entities;

var runtime = new RuntimeBuilder()
  .RegisterComponent<Position>(nameof(Position))
  .RegisterComponent<Velocity>(nameof(Velocity))
  .RegisterComponent<Health>(nameof(Health))
  .RegisterTag<Player>(nameof(Player))
  .Build();
using var world = runtime.CreateWorld();

// Prepare once. Archetypes created later are bound to the query automatically.
var movement = world.Query().Write<Position>().Read<Velocity>().None<Player>().Prepare();

var entities = new Entity[3];
for (var index = 0; index < entities.Length; index++)
{
  entities[index] = world.Create();
  world.Add(entities[index], new Position { Value = Vector3.Zero });
  world.Add(entities[index], new Velocity { Value = new Vector3(index + 1, 0, 0) });
}

world.Add<Player>(entities[2]);

using var commands = world.CreateCommandBuffer(entities.Length, entities.Length * Unsafe.SizeOf<Health>());
using (var scope = movement.Write())
{
  foreach (var chunk in scope)
  {
    var ids = chunk.Entities;
    var positions = chunk.Write<Position>();
    var velocities = chunk.Read<Velocity>();
    for (var row = 0; row < positions.Length; row++)
    {
      positions[row].Value += velocities[row].Value;
      commands.Add(ids[row], new Health { Value = 100 }); // recorded now, applied later
    }
  }
}

// Structural changes run only after every scope is released.
var result = commands.Playback();
Console.WriteLine($"{result.Succeeded} {result.AppliedCount}"); // True 2

commands.Reset();
commands.Set(entities[0], new Health { Value = 50 });
commands.Add<Health>(entities[0]); // fails: Health is already present
commands.Destroy(entities[1]);     // never runs: the suffix after a failure is skipped
result = commands.Playback();
Console.WriteLine($"{result.AppliedCount} {result.FailedCommandIndex} {result.Error}"); // 1 1 ComponentAlreadyPresent
commands.Reset();

// A buffer can also create entities. The result stands for the entity until playback creates it.
var spawned = commands.Create();
commands.Add(spawned, new Position { Value = new Vector3(9, 0, 0) });
commands.Add<Player>(spawned);
Console.WriteLine(world.EntityCount); // 3 (nothing is created yet)
result = commands.Playback();
var created = commands.Resolve(spawned);
Console.WriteLine($"{result.AppliedCount} {world.EntityCount} {world.Exists(created)}"); // 3 4 True

using (var read = world.Read())
{
  Console.WriteLine(read.Get<Position>(entities[0]).Value.X); // 1
  Console.WriteLine(read.Get<Health>(entities[0]).Value);     // 50
  Console.WriteLine(read.Has<Health>(entities[2]));           // False
  Console.WriteLine(read.Get<Position>(created).Value.X);     // 9
}

Console.WriteLine(world.Exists(entities[1])); // True
var statistics = world.GetStatistics();
Console.WriteLine($"{statistics.CommandsRecorded} {statistics.CommandsExecuted}"); // 8 6

[Component]
public struct Position : IComponent
{
  public Vector3 Value;
}

[Component]
public struct Velocity : IComponent
{
  public Vector3 Value;
}

[Component]
public struct Health : IComponent
{
  public int Value;
}

[Tag]
public readonly struct Player : IComponent
{
}
```

## Recording

- A buffer is bound to the World that created it and has a single producer. It is not thread-safe. Recording
  from several threads goes through a [parallel system](Parallel-Systems.md#recording-commands), which gives
  each thread a buffer of its own and hands the commands over in a fixed order.
- Recording is allowed at any time, including inside read, write, and query scopes. It validates the World,
  the handle shape, the registered type, and that tags carry no value. Entity liveness and component
  presence are decided at playback, so stale handles and conflicting commands are recorded.
- An `Entity` inside a value is recorded as it is, alive or not. One that does not exist yet goes through
  [`Reference`](#referring-to-a-deferred-entity).
- Values are copied as a shallow snapshot of the struct bytes when recorded; later changes to the source do
  not affect the command, and pointers inside a component keep no ownership. `Add<T>` without a value
  zero-initializes data at playback without running a constructor. `Set` never adds or migrates.
- `Destroy` leaves the [cleanup components](Cleanup-Components.md) of the entity. The commands that follow can still set
  and remove them; any other command on it fails with `EntityNotAlive`.
- `AddBuffer`, `SetBuffer`, and `AppendToBuffer` do the same for the elements of a
  [buffer](Buffers.md#creating-and-changing-with-commands).

## Enabling and disabling

- `SetEnabled<T>(entity, enabled)` records enabling or disabling a
  [component that can be disabled](Components-and-Storage.md#enabling-and-disabling). It accepts an `Entity`
  or a `DeferredEntity` and is applied in recorded order with the other commands.
- It is not a structural change: playback moves nothing. It still happens at playback, so inside a system it is
  the way to change the state, and the change takes effect when the buffer is played back.
- Playback fails with `ComponentAbsent` when the entity lacks the component, and with `EntityNotAlive` when it
  is gone.
- A component removed and added again by earlier commands of the same playback is enabled again.

## In systems and schedules

- A generated system receives a buffer by declaring a `CommandBuffer` parameter in `Execute`; see
  [systems and modules](Systems-and-Modules.md). Called by hand, its runner takes the buffer as an argument of
  `Run`, and the caller plays it back.
- In a [schedule](Schedules.md), each group owns one buffer, hands it to every system of the group that asks,
  and plays it back when the group ends. There is nothing to create, play back, or reset by hand.
- A [parallel system](Parallel-Systems.md#recording-commands) records the same way. Its commands reach the
  buffer in the order a sequential system records them, with two differences: a `DeferredEntity` it creates is
  only a target inside the `Execute` call that created it, and if `Execute` throws, nothing the run recorded
  reaches the buffer.

## Creating entities

- `Create()` records the creation of an empty entity and returns a `DeferredEntity`. `Add`, `Set`, `Remove`,
  `SetEnabled`, and `Destroy` accept it as a target, so the commands that follow can give the new entity its
  components.
- A `DeferredEntity` is not an `Entity`. The World does not accept it, and only the buffer that issued it accepts it.
  To store one in a component, use [`Reference`](#referring-to-a-deferred-entity). Recording a command on one that came
  from another buffer, from before a `Reset`, or that is `default` throws immediately and records nothing.
- Playback creates the entity when it reaches the creation, in recorded order. Commands on the deferred entity
  are then applied to the real one, with the same errors as for any entity: for example, a command recorded
  after `Destroy` of the same deferred entity fails with `EntityNotAlive`.
- After playback, `Resolve(deferred)` returns the created entity; `TryResolve` does the same without throwing.

  | Situation                                      | `Resolve`  | `TryResolve` |
  | ---------------------------------------------- | ---------- | ------------ |
  | Before playback                                | throws     | false        |
  | Playback completed                             | the entity | true         |
  | Playback failed after the creation was applied | the entity | true         |
  | Playback failed before reaching the creation   | throws     | false        |
  | After `Reset`, or a value of another buffer    | throws     | false        |
  | A value created inside a parallel system       | throws     | false        |

- There is no rollback. When playback fails, the entities created by the applied prefix stay in the World, and
  they still resolve so the application can clean them up.
- A created entity that was destroyed later still resolves, to a handle that is no longer alive.
- Resolution keeps working after the buffer is disposed, like `LastResult`.

### Referring to a deferred entity

`Reference(deferred)` returns an `Entity` to store in a component or a buffer element recorded in the same buffer.
Playback replaces it with the entity that was created:

```csharp
var tank = commands.Create();
commands.Add(tank, new Position { Value = spawnPoint });

var turret = commands.Create();
commands.Add(turret, new MountedOn { Target = commands.Reference(tank) });
```

- It works in `Add`, `Set`, `AddBuffer`, `SetBuffer`, and `AppendToBuffer`, on an `Entity` or a `DeferredEntity`, any
  number of times in one value. An entity can refer to itself.
- `Reference` accepts what a command accepts as a target, and fails in the same way.
- It is also how a system creates a parent and its children at once; see [hierarchies](Hierarchies.md).
- Until playback the handle names no entity: `Exists` is false for it, lookups find nothing, and it is not a target. Do
  not write it to the World directly, where nothing replaces it.
- The handle is only good for values recorded by the same buffer before its next `Reset`. In a
  [parallel system](Parallel-Systems.md#recording-commands), it is only good in the `Execute` call that created the
  entity.
- If the entity was destroyed later in the same recording, the value ends with its handle, which is no longer alive.

The handles are found by the function that maps the type for [snapshots](Snapshots.md#entities-inside-components). A
generated module has it. A component registered by hand needs one:

```csharp
builder.RegisterComponent<MountedOn>("MountedOn")
  .MapEntityReferences<MountedOn>(static (ref MountedOn mount, EntityReferenceMap map) =>
    mount.Target = map.Map(mount.Target));
```

Recording throws `InvalidOperationException`, and records nothing, when the value holds a reference:

| The reference                                                                           | What to do                                     |
| --------------------------------------------------------------------------------------- | ---------------------------------------------- |
| comes from another buffer, an earlier recording, or another `Execute` in parallel       | take it from the buffer that records the value |
| is where no function reaches it ([ROXY0008](diagnostics/ROXY0008.md)), or there is none | map the type by hand, as above                 |

The second case is only noticed in a buffer that gave out a reference since its last `Reset`.

The function runs on a copy of a value that may hold a reference as it is recorded, and again at playback if it does. It
does not run for other values. If it throws at playback, the result is `Unexpected` at that command and the exception is
rethrown; the component stays on the entity with the handle that names nothing.

### Cloning

`Clone(source)` records a [copy](Cloning.md) of an entity, with the ones that belong to it. It returns a `DeferredEntity`
like `Create`, so later commands can change the copy, `Reference` gives a handle to it, and `Resolve` finds it:

```csharp
var copy = commands.Clone(tank);
commands.Set(copy, new Position { Value = spawnPoint });
```

- The source is an `Entity` or a `DeferredEntity`. It is read at playback, so the copy has what earlier commands did to it,
  and nothing of what later ones do.
- It is one command without payload, and counts as one in `AppliedCount`, however many entities it creates.
- Playback fails with `EntityNotAlive` when the source is not alive by then, or
  [awaits cleanup](Cleanup-Components.md#when-the-entity-is-destroyed). A clone that fails creates nothing.
- An `Add` recorded right after it moves the copy, as for an entity that exists. It does not join it.

### Creating with components in one step

Playback applies a creation and the `Add` and `AddBuffer` commands recorded right after it for the same entity in one step. The
entity goes directly to the archetype with all those components, instead of migrating once per component. There is
nothing to ask for: record the components right after `Create()`.

```csharp
var enemy = commands.Create();
commands.Add<Enemy>(enemy);
commands.Add(enemy, new Position { Value = spawnPoint });
commands.Add<Shield>(enemy);               // created here with the three components
commands.SetEnabled<Shield>(enemy, false); // any other command ends the group
```

- The first command that is not an `Add` or `AddBuffer` of the same entity ends the group. A component added later
  migrates the entity, as it does for any other entity, so record commands on other entities before or after the whole
  set.
- `Set`, `SetBuffer`, `AppendToBuffer`, `Remove`, `SetEnabled`, and `Destroy` also end it, and are applied to the created
  entity as usual.
- Results do not change. Each command of a group counts in `AppliedCount` and in the statistics, and a failure is
  reported at the command that caused it. When a group cannot be applied, for example because memory ran out, its
  commands are applied one by one.
- The archetypes with only some of the components are not created, and entities already in them do not look changed
  to a [change filter](Queries.md#change-filters).
- On the World, `Create` followed by `Add` still migrates once per component, because each call takes effect at once.
  A [blueprint](Components-and-Storage.md#creating-with-components) creates entities there with all their components.

## Capacity

- Capacities passed to `CreateCommandBuffer` and `EnsureCapacity` are absolute totals with a minimum of eight elements
  per array; they never shrink. A creation or a clone is one command and needs no payload. The payload of a command on a
  buffer is the size of its elements.
- `Reset` keeps capacity and clears the recorded commands and `LastResult`.

## Playback

- `Playback()` requires no active access on the World and runs the commands in recorded order.
- It stops at the first failure: the applied prefix stays applied, the suffix never runs, and the
  `PlaybackResult` reports `AppliedCount`, `FailedCommandIndex`, `Error`, and its `Category` (semantic,
  resources, or unexpected). There is no rollback.
- Out-of-memory during preparation is reported as `ResourceExhausted`; any other unexpected exception is
  recorded as `Unexpected` and rethrown.
- Completed or faulted buffers refuse playback and recording until `Reset`; there is no replay or resumption.
- Misuse such as conflicting access or a disposed World throws before playback starts and keeps the buffer
  recordable.

## Lifetime

- Dispose buffers deterministically. Disposal is idempotent, works after the World is disposed, and leaves
  `State` and `LastResult` readable.

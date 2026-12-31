# Cleanup components

A component can hold something that is not in the World: a body in a physics engine, a sound that plays, a socket. When
its entity is destroyed, that has to be released, and the handle is in the component that would be gone. A cleanup
component stays when its entity is destroyed, until a system releases what it holds and removes it.

## Example

This complete `Program.cs` creates a body for each entity with a position, and releases it when the entity is
destroyed:

```csharp
using System;
using System.Collections.Generic;
using Roxy.Entities;

var physics = new Physics();
var runtime = new RuntimeBuilder().AddModule<GameModule>().Build();
using var world = runtime.CreateWorld();
using var schedule = world.Schedule()
  .Group("Create", group => group.Add(new CreateBodies(physics)))
  .Group("Release", group => group.Add(new ReleaseBodies(physics)))
  .Build();

var crate = world.Create();
world.Add(crate, new Position { X = 1 });
var barrel = world.Create();
world.Add(barrel, new Position { X = 2 });
schedule.Run();
Console.WriteLine(physics.Count); // 2

world.Destroy(crate);
Console.WriteLine(world.Exists(crate));            // False
Console.WriteLine(world.IsAwaitingCleanup(crate)); // True: its body still exists
schedule.Run();
Console.WriteLine(world.IsAwaitingCleanup(crate)); // False
Console.WriteLine(physics.Count);                  // 1

[Module]
public partial struct GameModule;

[Component]
public struct Position : IComponent
{
  public float X;
}

[Component]
public struct Body : ICleanupComponent
{
  public int Handle;
}

[System]
[WithNone<Body>]
public readonly partial struct CreateBodies(Physics physics) : ISystem
{
  public void Execute(Entity entity, in Position position, CommandBuffer commands)
    => commands.Add(entity, new Body { Handle = physics.Create(position.X) });
}

[System]
[WithAll<AwaitingCleanup>]
public readonly partial struct ReleaseBodies(Physics physics) : ISystem
{
  public void Execute(Entity entity, in Body body, CommandBuffer commands)
  {
    physics.Release(body.Handle);
    commands.Remove<Body>(entity);
  }
}

// Stands for an engine that is not part of the World.
public sealed class Physics
{
  private readonly HashSet<int> _bodies = new();
  private int _last;

  public int Count => _bodies.Count;

  public int Create(float x)
  {
    _bodies.Add(++_last);
    return _last;
  }

  public void Release(int handle) => _bodies.Remove(handle);
}
```

## Declaring

- The type implements `ICleanupComponent` instead of `IComponent`, or as well as `IBufferElement`. It can be a
  component, a tag, or the element of a [buffer](Buffers.md). Nothing else changes: it is registered, added, queried,
  and removed like any other.
- It cannot be [disabled](Components-and-Storage.md#enabling-and-disabling). Queries skip a disabled component, so
  nothing would find what it holds. The analyzers report it as [ROXY0012](diagnostics/ROXY0012.md), and registering it
  by hand throws `InvalidOperationException`.

## When the entity is destroyed

`World.Destroy`, or a `Destroy` played back from a [command buffer](Command-Buffers.md), removes every other component
and adds the tag `AwaitingCleanup`. From then on, the entity is dead for everything but the cleanup components it still
has:

| For a destroyed entity that awaits cleanup                 | Result                                                |
| ---------------------------------------------------------- | ----------------------------------------------------- |
| `World.Exists`                                             | `false`                                               |
| `World.IsAwaitingCleanup`                                  | `true`                                                |
| Reading, writing, or removing a cleanup component it has   | works                                                 |
| Reading, writing, or removing a component it does not have | fails as for an entity that is not alive              |
| `Add` or `AddBuffer` of any component, and `Destroy`       | fails as for an entity that is not alive              |
| `Has`                                                      | whether the component is there                        |
| A [lookup](Queries.md#lookups)                             | finds the cleanup components it has, and nothing else |

- Removing the last cleanup component frees the entity. There is nothing else to call.
- With several cleanup components, each system releases and removes its own, in any order. The last one frees the
  entity.
- An entity without cleanup components is destroyed at once, as always.
- Removing a cleanup component from a living entity only removes it. The entity stays alive, even with no components
  left.
- Removing it never releases anything by itself. Release what it holds first.
- The runtime alone adds and removes `AwaitingCleanup`. Every runtime has it, without registering it.
- When memory runs out, `Destroy` throws `OutOfMemoryException`, or its command fails with `ResourceExhausted`, and the
  entity stays alive as it was. Removing the last cleanup component of a destroyed entity needs no memory.

## When the entity is cloned

A [clone](Cloning.md) does not get the cleanup components, because the source still has to release what they hold. The copy
of a crate is an entity with `Position` and without `Body`, and `CreateBodies` gives it a body of its own.

## Finding what to release

A [query](Queries.md) that requires a cleanup component selects living and destroyed entities. A filter tells them
apart:

| Filter                      | Selects                                                                           |
| --------------------------- | --------------------------------------------------------------------------------- |
| `WithAll<AwaitingCleanup>`  | only destroyed entities                                                           |
| `WithNone<AwaitingCleanup>` | only living entities                                                              |
| `WithNone<Position>`        | entities that lost `Position`, either because they were destroyed or on their own |

The last one also releases the body of a living entity whose `Position` was removed. Use it when the body should not
outlive the component that asked for it.

- A query that already read a cleanup component now also gets destroyed entities. Add `WithNone<AwaitingCleanup>` where
  only the living matter, such as when moving bodies.
- A query that requires nothing, because it has no `All`, `Any`, `Read`, or `Write`, selects only living entities.
- [Destroying every entity](Queries.md#changing-every-entity) of a query that requires a cleanup component needs
  `None<AwaitingCleanup>()`. Without it, one entity that already awaits cleanup refuses the whole change. Removing a
  cleanup component through a query works on living and destroyed entities.
- Moving to `AwaitingCleanup` counts as a change for a [change filter](Queries.md#change-filters) on what is left.

## Releasing exactly once

What a system releases and the command that removes the component are two steps. If the playback stops between them,
the component is still there, and the next run releases the same handle again. A playback stops at the first command
that fails, such as one that adds a component that is already there.

- Give the systems that release a [group](Schedules.md) of their own. Every command it plays back is then the removal of
  a component that is there.
- Or make releasing the same handle twice harmless, as in the example above.

Two systems must not release the same component either. In the example, `ReleaseBodies` is the only one that removes
`Body`.

## Before disposing the World

`World.Dispose` frees the memory of the World and does not run systems. What the cleanup components hold, of living and
destroyed entities, has to be released before:

```csharp
var bodies = world.Query().Read<Body>().Prepare(); // living and destroyed
using (var scope = bodies.Read())
{
  foreach (var chunk in scope)
  {
    foreach (ref readonly var body in chunk.Read<Body>())
    {
      physics.Release(body.Handle);
    }
  }
}

world.Dispose();
```

## After restoring a snapshot

[Snapshots](Snapshots.md) save the entities that await cleanup, and restore them as they were. The handles in their
components are only bytes. In another process they name nothing, or something else, so do not release them. Remove the
components before the first run:

```csharp
var bodies = world.Query().All<Body>().Prepare(); // living and destroyed
world.Remove<Body>(bodies);
```

The destroyed entities are freed, and `CreateBodies` gives new bodies to the living ones.

In the same process, such as when rewinding, the handles of the snapshot may still be valid, and the World it was taken
from holds the same ones. Decide which of the two releases them.

A type can stop being a cleanup component between a save and its restore. The entities that await cleanup then lose it,
and the ones with nothing left are freed.

## In hierarchies

The buffer of children in [`Roxy.Entities.Transforms`](Hierarchies.md#destroying) is a cleanup component, which is how the
children of a destroyed parent are found. An application that uses it has to run its system, which removes it.

## Cost

- Destroying an entity with cleanup components moves it to another chunk, like adding a component, instead of only
  removing it. An entity without them costs what it did. [Benchmarks](Benchmarks.md) compare both.
- `World.EntityCount` counts only living entities. `WorldStatistics.AwaitingCleanupCount` counts the ones that wait; a
  number that only grows means that no system removes some cleanup component.

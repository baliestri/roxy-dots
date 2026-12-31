# Hierarchies

A turret sits on a tank, a weapon is in a hand, a wheel turns with its car. `Roxy.Entities.Transforms` gives entities a
parent: they move with it, and are destroyed with it unless they ask to stay. It is a separate package, based on
`System.Numerics` and without an engine; `Roxy.Entities` itself knows nothing about parents or space.

```shell
dotnet add package Roxy.Entities.Transforms
```

The package targets `net8.0` and `net10.0`, and brings `Roxy.Entities` with it, including the source generator and the
analyzers.

## Example

In this complete `Program.cs`, a system creates a tank with a turret and a weapon in one command buffer. The tank drives,
and is then destroyed. The turret goes with it, and the weapon stays where the tank fell:

```csharp
using System;
using System.Numerics;
using Roxy.Entities;
using Roxy.Entities.Transforms;

var runtime = new RuntimeBuilder().AddModule<TransformModule>().AddModule<GameModule>().Build();
using var world = runtime.CreateWorld();
using var schedule = world.Schedule()
  .Group("Simulation", group => group.Add<OrderTanks>().Add<DriveTanks>())
  .Group("Transforms", group => group.Add<TransformSystem>())
  .Build();

world.Add(world.Create(), new TankOrder { Position = new Vector3(10, 0, 0) });
schedule.Run();

var tank = world.Query().All<Speed>().Prepare().Single();
var weapon = world.Query().All<SurvivesParent>().Prepare().Single();
Report(); // <10, 3, 0>

schedule.Run();
Report(); // <12, 3, 0>: the tank moved, and the weapon with it

world.Destroy(tank);
schedule.Run();
Report(); // <12, 3, 0>
Console.WriteLine(world.EntityCount); // 1: the turret is gone too

void Report()
{
  using var read = world.Read();
  Console.WriteLine(read.Get<WorldTransform>(weapon).Value.Translation);
}

[Module]
public partial struct GameModule;

[Component]
public struct TankOrder : IComponent
{
  public Vector3 Position;
}

[Component]
public struct Speed : IComponent
{
  public float Value;
}

[System]
public readonly partial struct OrderTanks : ISystem
{
  public void Execute(Entity entity, in TankOrder order, CommandBuffer commands)
  {
    commands.Destroy(entity);

    var tank = Place(commands, order.Position);
    commands.Add(tank, new Speed { Value = 2 });

    var turret = Place(commands, new Vector3(0, 2, 0));
    commands.Add(turret, new Parent { Value = commands.Reference(tank) });

    var weapon = Place(commands, new Vector3(0, 1, 0));
    commands.Add(weapon, new Parent { Value = commands.Reference(turret) });
    commands.Add<SurvivesParent>(weapon);
  }

  private static DeferredEntity Place(CommandBuffer commands, Vector3 position)
  {
    var entity = commands.Create();
    commands.Add(entity, LocalTransform.Identity with { Position = position });
    commands.Add<WorldTransform>(entity);
    return entity;
  }
}

[System]
public readonly partial struct DriveTanks : ISystem
{
  public void Execute(ref LocalTransform transform, in Speed speed)
    => transform.Position.X += speed.Value;
}
```

## Components

| Component        | Written by      | Holds                                                               |
| ---------------- | --------------- | ------------------------------------------------------------------- |
| `Parent`         | the application | the parent of the entity                                            |
| `LocalTransform` | the application | position, rotation, and scale relative to the parent                |
| `SurvivesParent` | the application | nothing; it is a tag                                                |
| `WorldTransform` | the system      | where the entity is in the world, as a `Matrix4x4`                  |
| `Child`          | the system      | one child per element, in a [buffer](Buffers.md), in no fixed order |

- `TransformModule` registers them. Add it next to the module of the application.
- Give an entity that is somewhere both `LocalTransform` and `WorldTransform`. The system does not add either.
- `LocalTransform.Identity` is where to start. The default value has zero scale.
- `WorldTransform` is a matrix because a rotated child of a parent with a different scale on each axis is sheared, which
  position, rotation, and scale cannot hold. Vectors are rows: the translation is in the fourth one, and
  `world = local * parent`.
- `LocalTransform.FromMatrix` splits a matrix and `ToMatrix` makes one. A matrix with shear loses it, and keeps its position
  and the direction of its X axis.
- An entity without `LocalTransform` or `WorldTransform` can have a parent and children. The ones of its parent count for
  its children, so it can group others without being anywhere itself.

## Attaching, moving, and detaching

These are the ordinary operations on `Parent`:

|                             | World                                                                           | [Command buffer](Command-Buffers.md)                |
| --------------------------- | ------------------------------------------------------------------------------- | --------------------------------------------------- |
| Attach                      | `world.Add(child, new Parent { Value = tank })`                                 | `commands.Add(child, new Parent { Value = tank })`  |
| Move to another parent      | `write.Set(child, new Parent { Value = other })`, in a scope of `world.Write()` | `commands.Set(child, new Parent { Value = other })` |
| Detach                      | `world.Remove<Parent>(child)`                                                   | `commands.Remove<Parent>(child)`                    |
| Attach to a deferred entity |                                                                                 | `new Parent { Value = commands.Reference(tank) }`   |

- Everything else follows when the system runs. Only the last `Parent` before a run counts.
- `LocalTransform` keeps its value, which is then relative to the new parent, or to the world. To keep the entity in place,
  change it too.
- A `Parent` with the default value means no parent. The system removes it.

## The system

`TransformSystem` goes **alone in a group, after the groups that change parents and transforms**, as in the example. The
[commands](Schedules.md) of a group are only applied when it ends, so in the same group it would miss them. By hand, call
`TransformSystem.Prepare(world)` once and `Run()` when needed, while nothing else accesses the World.

One run brings everything up to date, at any depth:

|                                    | Between the change and the system                           | After the system                     |
| ---------------------------------- | ----------------------------------------------------------- | ------------------------------------ |
| `Parent`                           | the new one                                                 | the same                             |
| `Child`                            | the list of the last run, which may name destroyed entities | agrees with `Parent`                 |
| `WorldTransform`                   | the one of the last run, or zero for a new entity           | agrees with every transform above it |
| The children of a destroyed parent | alive, with a `Parent` that does not exist                  | destroyed, or without `Parent`       |

A system that needs the new state goes in a later group.

- **Only what moved is computed**, with everything below it. `WorldTransform` is not written elsewhere, so a
  [change filter](Queries.md#change-filters) on it delivers the chunks in which something moved. As for any filter, what
  shares a chunk with it is delivered too.
- **Workers:** the entities without parent and children are computed by the [workers](Parallel-Systems.md) of the runtime.
  Hierarchies are computed on the calling thread. The result has the same bits with and without workers.
- **In a concurrent group** the system never runs at the same time as another one, because it changes the structure of the
  World.

## Destroying

`world.Destroy(tank)` and `commands.Destroy(tank)` are all it takes. The next run destroys its children, at any depth.

- **A child with `SurvivesParent`** is detached instead, with its own children. Its `LocalTransform` becomes its last
  `WorldTransform`, so it stays where it was, except for any shear. The tag is on the child because the answer differs
  between the children of one parent: the turret goes with the tank, and its crew does not.
- **To keep every child once,** remove their `Parent` before destroying the parent.
- **A child that got another parent** before the run stays with the new one, whatever happened to the first.
- Any entity whose parent is not alive when the system runs is treated in this way, even if the parent was already gone when
  it was attached.
- Until the system runs, a destroyed parent or child
  [awaits cleanup](Cleanup-Components.md#when-the-entity-is-destroyed), because `Child` is a cleanup component. An
  application that uses `Parent` has to run the system, or these entities are never freed.
- [Other cleanup components](Cleanup-Components.md) of the destroyed entities stay, for the systems that release them.

For the same reason, a query that requires `Child` also selects parents that were destroyed since the last run. Leave them
out when destroying [every entity of a query](Queries.md#changing-every-entity), which is refused otherwise:

```csharp
var parents = world.Query().All<Child>().None<AwaitingCleanup>().Prepare();
world.Destroy(parents);
```

## Cloning

`world.Clone(tank)` and `commands.Clone(tank)` [copy](Cloning.md) the tank with everything below it, because `Child` says
that the children belong to it. The next run of the system attaches the copied turret to the copied tank. Until then, the
copies have the `WorldTransform` of their sources.

```csharp
var copy = commands.Clone(tank);
commands.Set(copy, LocalTransform.Identity with { Position = spawnPoint });
```

- Cloning a turret copies it with its weapon. The copy keeps its `Parent`, so it becomes another child of the same tank.
- `SurvivesParent` is copied like any component.

What is copied is the hierarchy **as the last run left it**, because `Child` is only brought up to date then. In a schedule,
the commands of a group are applied before a later group with `TransformSystem`, so this only concerns changes of the same
run. Do not clone a hierarchy in the run that creates it:

| Since the last run, a child was      | When its parent is cloned                                   |
| ------------------------------------ | ----------------------------------------------------------- |
| attached, or created with its parent | it is not cloned                                            |
| destroyed                            | it is not cloned                                            |
| detached                             | it is cloned, without a parent                              |
| moved to another parent              | it is cloned, and its copy is attached to that other parent |

## What is refused

Both are found before the system changes anything, and stop the [schedule](Schedules.md) like any exception. Every run
throws until the cause is gone, and the next one misses nothing.

- **A cycle.** An entity that is its own ancestor throws `HierarchyCycleException`. Its `Entities` are the ones of the cycle:
  each is a child of the next, and the last is the first again.
- **A parent of another World** throws `InvalidOperationException`.

`Parent` is an ordinary component, so neither can be noticed when it is written.

## Snapshots

[Snapshots](Snapshots.md) save hierarchies like everything else, and the handles in them are mapped to the restored World. A
snapshot taken between a change and the system is finished by the first run after restoring. Otherwise, that run finds
nothing to compute.

Prepare the system, or build its schedule, after restoring. One that already ran on the World compares with the versions it
saw before, and may miss what was restored.

## Drawing with an engine

`InstanceTransform` of the [Godot](Godot.md) and [Stride](Stride.md) packages has the same fields. One system converts what
moved, in a group after the one of `TransformSystem`:

```csharp
[System]
[Parallel]
[WithChanged<WorldTransform>]
public readonly partial struct ConvertTransforms : ISystem
{
  public void Execute(in WorldTransform transform, ref InstanceTransform instance)
  {
    var world = transform.Value;
    instance = new InstanceTransform
    {
      BasisXX = world.M11, BasisXY = world.M12, BasisXZ = world.M13,
      BasisYX = world.M21, BasisYY = world.M22, BasisYZ = world.M23,
      BasisZX = world.M31, BasisZY = world.M32, BasisZZ = world.M33,
      OriginX = world.M41, OriginY = world.M42, OriginZ = world.M43,
    };
  }
}
```

The package does not follow the nodes or entities of an engine, and has no physics or animation. For 2D, leave Z at zero.

## Cost

- When nothing changed, a run only looks at the versions of the chunks.
- When something changed, the entities in its chunk are compared with what their transforms give. What moved, and everything
  below it, is then computed one entity at a time, through [lookups](Queries.md#lookups).
- That is what a parent costs. With 100,000 entities that all move, a run took about 1.3 ms without parents, less than 1 ms
  with eleven workers, and 15 to 25 ms in hierarchies, which do not use them, on the machine we measured (AMD Ryzen 5 5600G,
  .NET 10). Only give a parent to what needs one. Hierarchies that do not move cost almost nothing.
- Updating transforms allocates no managed memory once the lists of the system have grown to what the World needs. A run that
  destroys, attaches, or detaches changes the structure, and then the World may allocate
  [as for any structural change](Memory-and-Observability.md#allocation).
- [Benchmarks](Benchmarks.md) compare the system with a loop over arrays.

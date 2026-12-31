# Cloning

A clone is a copy of an entity that exists: with the same components, values, buffers, and enabled states, and with
copies of the entities that belong to it. A tank is set up once, by hand or from a [snapshot](Snapshots.md), and spawned
as often as needed.

## Example

In this complete `Program.cs`, a tank knows its turret and lists its wheels. Copying the tank copies all of them:

```csharp
using System;
using Roxy.Entities;

var runtime = new RuntimeBuilder().AddModule<GameModule>().Build();
using var world = runtime.CreateWorld();

var turret = world.Create();
world.Add(turret, new Turret { Angle = 90 });
var wheels = new[] { world.Create(), world.Create() };

var tank = world.Create();
world.Add(tank, new Tank { Turret = turret });
world.Add(tank, new Position { X = 1 });
world.AddBuffer<Wheel>(tank, [new Wheel { Value = wheels[0] }, new Wheel { Value = wheels[1] }]);

foreach (var wheel in wheels)
{
  world.Add(wheel, new Axle { Tank = tank });
}

var copy = world.Clone(tank);
Console.WriteLine(world.EntityCount); // 8: two tanks, two turrets, and four wheels

using (var write = world.Write())
{
  write.Set(copy, new Position { X = 5 });

  var copiedTurret = write.Get<Tank>(copy).Turret;
  Console.WriteLine(copiedTurret == turret); // False: the copy has a turret of its own
  Console.WriteLine(write.Get<Turret>(copiedTurret).Angle); // 90

  var copiedWheel = write.GetBuffer<Wheel>(copy)[0].Value;
  Console.WriteLine(write.Get<Axle>(copiedWheel).Tank == copy); // True: its wheels name the copy
}

// Many at once, with other positions.
using (var copies = world.CloneMany(tank, 1_000))
{
  var x = 0;
  foreach (var chunk in copies)
  {
    foreach (ref var position in chunk.Write<Position>())
    {
      position.X = x++;
    }
  }
}

Console.WriteLine(world.EntityCount); // 4008

[Module]
public partial struct GameModule;

// The turret and the wheels belong to the tank, so they are cloned with it.
[Component]
public struct Tank : ILinkComponent
{
  public Entity Turret;
}

[BufferElement]
public struct Wheel : IBufferElement, ILinkComponent
{
  public Entity Value;
}

// A wheel only knows its tank. Cloning a wheel does not clone the tank.
[Component]
public struct Axle : IComponent
{
  public Entity Tank;
}

[Component]
public struct Position : IComponent
{
  public float X;
}

[Component]
public struct Turret : IComponent
{
  public float Angle;
}
```

## Blueprint or clone

| Use a [blueprint](Components-and-Storage.md#creating-with-components) | Use a clone                                              |
| --------------------------------------------------------------------- | -------------------------------------------------------- |
| when the values are known in code                                     | when the entity exists already, or was loaded            |
| for one entity                                                        | for one entity, or for one with others that belong to it |

Any entity can be cloned, so nothing marks one as a template. If a World keeps entities only to copy them, give them a
tag of the application, and leave it out of the queries of its systems with `None<Template>()`. The copies have the tag
too, so remove it from them.

## What a copy has

| In the source                                | In the copy                                              |
| -------------------------------------------- | -------------------------------------------------------- |
| A component or tag                           | the same, with the same value                            |
| Whether it is enabled                        | the same                                                 |
| A [buffer](Buffers.md)                       | its own elements, without the room that was not in use   |
| A [cleanup component](Cleanup-Components.md) | nothing, because two entities must not release one thing |
| A handle to an entity that is cloned with it | the copy of that entity                                  |
| Any other handle                             | the same                                                 |

- Changing one of the two never changes the other.
- A system that gives a body to every entity without one also gives one to the copy, as to a new entity.
- The copies go to the chunks of entities with the same components, which is often the one of the source. A
  [change filter](Queries.md#change-filters) delivers these chunks, as when any entity is created.
- An entity that was destroyed and [awaits cleanup](Cleanup-Components.md#when-the-entity-is-destroyed) is not alive, and
  cannot be cloned.

## What belongs to an entity

A component or buffer element that implements `ILinkComponent` says that the entities in it belong to the one that has it.
Cloning follows it to them, then follows their own links, at any depth.

- An entity is cloned once, however many links lead to it. Links in a circle are fine.
- Every `Entity` in the type counts. One that is `default`, or whose entity is not alive, adds nothing.
- A disabled link counts. So does a [cleanup component](Cleanup-Components.md): it is followed, although it is not copied.
- **Only cloning follows links.** Destroying a tank leaves its wheels. For a parent that takes its children along, use
  [hierarchies](Hierarchies.md#cloning), whose list of children is a link.
- A handle in a component that is not a link is not followed. The target of a turret is not part of the tank.

The handles are found by the function that maps the type for [snapshots](Snapshots.md#entities-inside-components). A
generated module has it. A link that was registered by hand and has none makes `RuntimeBuilder.Build` throw
`InvalidOperationException`:

```csharp
builder.RegisterBuffer<Wheel>("Wheel")
  .MapEntityReferences<Wheel>(static (ref Wheel wheel, EntityReferenceMap map) => wheel.Value = map.Map(wheel.Value));
```

In a component that is not a link, a handle that no function reaches ([ROXY0008](diagnostics/ROXY0008.md)) is copied as it
is. In the copy, it still names the entity of the source.

### Finding the copies

`Clone` returns the copy of the entity it was given. The others are reached from it, in the same way as in the source: a
field such as `Tank.Turret` holds the copied turret, and a buffer lists the copies in the order of the source.

## Other values

| Where                                     | How                                                               |
| ----------------------------------------- | ----------------------------------------------------------------- |
| One copy                                  | `Set` in a scope of `world.Write()`                               |
| Many copies                               | `Write<T>()` and `WriteBuffers<T>()` of the chunks of `CloneMany` |
| In a [command buffer](Command-Buffers.md) | `commands.Set(copy, ...)`, or any other command                   |

The scope of `CloneMany` is the one of [`CreateMany`](Components-and-Storage.md#creating-with-components). It shows the
copies of the entity it was given, not of the ones that belong to it, and holds exclusive access until it is disposed. The
copies exist when `CloneMany` returns, so filling them in is optional.

## From a system

Like any structural change, `Clone` and `CloneMany` need exclusive access to the World. A system records the copy:

```csharp
[System]
public readonly partial struct SpawnTanks : ISystem
{
  public void Execute(ref Factory factory, in Position position, CommandBuffer commands)
  {
    if (--factory.Remaining >= 0)
    {
      var tank = commands.Clone(factory.Template);
      commands.Set(tank, new Position { X = position.X });
    }
  }
}
```

- **The source is read at playback.** Commands recorded before the clone are in the copy, and the ones after it are not.
- The result is a [`DeferredEntity`](Command-Buffers.md#creating-entities), like the one of `Create`. It takes commands,
  `Reference` gives a handle to store, and `Resolve` finds the entity after playback.
- The source can be a `DeferredEntity` too. The entities that belong to it are copied if an earlier command linked them.
- The copies of the others can be reached after playback, not while recording.
- It is one command, however many entities it creates.

## When it fails

A clone that fails creates nothing. The same is true for all the copies of `CloneMany`.

| Cause                                      | On the World                | At playback                        |
| ------------------------------------------ | --------------------------- | ---------------------------------- |
| The source is not alive, or awaits cleanup | `InvalidOperationException` | `EntityNotAlive`                   |
| An access is active                        | `InvalidOperationException` | `Playback` throws before it starts |
| Memory runs out                            | `OutOfMemoryException`      | `ResourceExhausted`                |
| A function that maps handles throws        | its exception               | `Unexpected`, and its exception    |

## Cost

- **Many copies** take as long as the same entities from a blueprint: 16 to 17 ns each for about a thousand, and 25 to 54 ns
  for a hundred thousand, with one to six components, on the machine we measured (AMD Ryzen 5 5600G, .NET 10).
- **References** between the copies add to that, because each handle is replaced on its own: about 14 ns for one handle in an
  entity that refers to itself. A tank with four wheels that name it took about 45 ns per entity.
- **One copy** also pays for finding what belongs to the entity and where it goes: 200 to 380 ns, three to four times as long
  as `Create` of a blueprint. Use `CloneMany` for many.
- **Recording** one takes about 15 ns, and playing it back as long as `Clone`.
- Cloning allocates no managed memory
  [once there is room in the chunks](Memory-and-Observability.md#allocation). [Benchmarks](Benchmarks.md) compare all of
  this.

# Buffers

A buffer is a component whose value is a list: the items of an inventory, the points of a path, the targets of a
turret. Each entity has its own, of any length, and it grows and is freed with the entity.

## Example

This complete `Program.cs` gives entities a path, extends it, and walks it:

```csharp
using System;
using Roxy.Entities;

var runtime = new RuntimeBuilder().AddModule<GameModule>().Build();
using var world = runtime.CreateWorld();

var scout = world.Create();
world.AddBuffer<Waypoint>(scout, [new Waypoint { X = 1 }, new Waypoint { X = 2 }]);
var guard = world.Create();
world.Add<Waypoint>(guard); // starts empty

using (var write = world.Write())
{
  var path = write.GetBuffer<Waypoint>(scout);
  path.Add(new Waypoint { X = 3 });
  path[0].X = 10;
}

var paths = world.Query().Read<Waypoint>().Prepare();
using (var scope = paths.Read())
{
  foreach (var chunk in scope)
  {
    var buffers = chunk.ReadBuffers<Waypoint>();
    for (var row = 0; row < buffers.Count; row++)
    {
      float distance = 0;
      foreach (ref readonly var point in buffers[row].AsReadOnlySpan())
      {
        distance += point.X;
      }

      Console.WriteLine(distance); // 15, then 0
    }
  }
}

[Module]
public partial struct GameModule;

[BufferElement(InlineCapacity = 4)]
public struct Waypoint : IBufferElement
{
  public float X;
}
```

## Declaring

- The element is an `unmanaged` struct marked with `[BufferElement]` that implements `IBufferElement`. An entity has at
  most one buffer of each element type.
- A [module](Systems-and-Modules.md) registers it like any component. By hand, call
  `RuntimeBuilder.RegisterBuffer<T>(name)`.
- `IBufferElement` is an `IComponent`, so everything that asks only for presence accepts it: `Add<T>(entity)`, which
  starts empty, `Remove<T>`, `Has<T>`, the filters of a [query](Queries.md), and `Add<T>()` in a
  [blueprint](Components-and-Storage.md#creating-with-components). What takes or returns one value, such as
  `Add(entity, value)`, `Get<T>`, or `chunk.Read<T>()`, throws `InvalidOperationException`.
- A buffer cannot be disabled. The [analyzers](Diagnostics.md) check these rules.

## Reading and writing

| From                                               | Read                                             | Write                                             |
| -------------------------------------------------- | ------------------------------------------------ | ------------------------------------------------- |
| [A scope](Components-and-Storage.md#access-scopes) | `GetBuffer<T>(entity)`                           | `GetBuffer<T>(entity)`                            |
| [A chunk](Queries.md)                              | `chunk.ReadBuffers<T>()[row]`                    | `chunk.WriteBuffers<T>()[row]`                    |
| [A lookup](Queries.md#lookups)                     | `chunk.ReadBufferLookup<T>().TryFind(entity, …)` | `chunk.WriteBufferLookup<T>().TryFind(entity, …)` |

- The query declares access as for any component: `Read<T>()`, `Write<T>()`, `ReadLookup<T>()`, or `WriteLookup<T>()`.
  `PreparedQuery.Buffers<T>()` and `BufferLookup<T>()` resolve a handle once, like `Column<T>()` and `Lookup<T>()`.
- `ReadBuffer<T>` has `Length`, an indexer, and `AsReadOnlySpan()`.
- `WriteBuffer<T>` also has `Add`, `AddRange`, `RemoveAt`, which keeps the order, `RemoveAtSwapBack`, which does not,
  `Resize`, `Clear`, `EnsureCapacity`, `TrimExcess`, and `AsSpan()`.
- None of them is a structural change, so entities do not move when a buffer grows. `World.AddBuffer` is one, like
  `World.Add`.
- For a [change filter](Queries.md#change-filters), borrowing a buffer for writing is the change, as for any component:
  `GetBuffer` of a write scope, `WriteBuffers`, and a `TryFind` of a `WriteBufferLookup<T>` that finds the entity.
- In a [parallel traversal](Parallel-Systems.md), the work can change and grow the buffers of the rows of its chunk.

**A span or `ref` of a buffer is valid until the buffer grows or is trimmed.** After `Add`, `AddRange`, `Resize`,
`EnsureCapacity`, or `TrimExcess`, take it again. Nothing detects the use of an old one. A `WriteBuffer<T>` itself
stays valid until its scope ends, and copies of it see the same elements.

## Creating and changing with commands

Inside a traversal or a system, record the change in a [command buffer](Command-Buffers.md). It accepts an `Entity` or a
`DeferredEntity`:

```csharp
var scout = commands.Create();
commands.AddBuffer<Waypoint>(scout, [new Waypoint { X = 1 }, new Waypoint { X = 2 }]);
commands.AppendToBuffer(scout, new Waypoint { X = 3 });
commands.SetBuffer<Waypoint>(guard, []); // the guard stays where it is
```

| Command          | What playback does                      | Fails when the entity                          |
| ---------------- | --------------------------------------- | ---------------------------------------------- |
| `AddBuffer`      | adds the buffer with these elements     | already has it, with `ComponentAlreadyPresent` |
| `SetBuffer`      | replaces all of its elements            | does not have it, with `ComponentAbsent`       |
| `AppendToBuffer` | adds one or several elements to the end | does not have it, with `ComponentAbsent`       |

- The elements are copied when the command is recorded, into the payload of the command buffer.
- `AddBuffer` is a structural change. The other two never move the entity, and count as a change of the buffer.
- An `AddBuffer` recorded right after a creation
  [joins it](Command-Buffers.md#creating-with-components-in-one-step), like an `Add`.

A [blueprint](Components-and-Storage.md#creating-with-components) takes the first elements with `AddBuffer`, and each
entity gets its own copy. While `CreateMany` is open, `chunk.WriteBuffers<T>()` changes them:

```csharp
var patrol = world.Blueprint().AddBuffer<Waypoint>([new Waypoint { X = 1 }]).Prepare();
using (var created = patrol.CreateMany(1_000))
{
  foreach (var chunk in created)
  {
    var paths = chunk.WriteBuffers<Waypoint>();
    for (var row = 0; row < paths.Count; row++)
    {
      paths[row].Add(new Waypoint { X = row });
    }
  }
}
```

## Inline capacity

The first elements of each buffer live in the chunk, next to the other components of the entity. When they do not fit,
all of them move to one block of native memory that belongs to the entity, and the room in the chunk stays unused.

- `InlineCapacity` is how many elements the chunk has room for. Without it, as many as fit in 128 bytes.
- That room is taken for every entity, used or not, along with a header of 16 bytes, rounded up to 16 bytes. More room
  per entity means fewer entities per chunk, for everything that traverses them.
- Choose the length that most entities have. Choose zero when lengths vary a lot, when buffers are long, or when they
  are rarely read together with the other components.

Outside the chunk, a buffer doubles its room when it needs more. Removing elements or clearing it keeps the room, so
filling it again allocates nothing. `TrimExcess()` gives back what is not used, and moves the elements into the chunk
when they fit there.

## Memory

- The World frees the block of a buffer when the entity is destroyed, when the buffer is removed, and when the World is
  disposed. Nothing has to be disposed by hand.
- Adding or removing another component moves the entity to another chunk, but not the block: only its address is copied.
- Blocks come from the [allocator of the World](Native-Collections.md#allocators-for-worlds). Growing takes a lock,
  because the threads of a parallel traversal share it. Reading, and adding where there is room, does not.
- `World.GetStatistics()` reports `BufferBlockCount` and `BufferBytes`: how many buffers are outside their chunks, and
  how many bytes they take.
- When memory runs out, the call throws `OutOfMemoryException` and the buffer stays as it was. A command fails with
  `ResourceExhausted`, and a blueprint creates nothing.

## Snapshots

[Snapshots](Snapshots.md) save the elements of every buffer, not where they are or how much room they have. The inline
capacity can therefore change between a save and its restore. A restored buffer is in the chunk when it fits there, and
otherwise in memory of its exact size.

The rules for components apply to the element: its layout hash, `[FormerName]`, `IMigratesTo<T>`, which converts each
element, and the handles inside it. A buffer does not become a component of the same name, or the other way around.

## Limits

- `Execute` of a [generated system](Systems-and-Modules.md) cannot take a buffer yet. Use a prepared query.
- An element can have up to 16 KiB.

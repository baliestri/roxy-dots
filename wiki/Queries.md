# Queries

A prepared query selects archetypes once and then traverses their chunks through spans.

```csharp
var movement = world.Query().Write<Position>().Read<Velocity>().None<Player>().Prepare();

using (var scope = movement.Write())
{
  foreach (var chunk in scope)
  {
    var positions = chunk.Write<Position>();
    var velocities = chunk.Read<Velocity>();
    for (var row = 0; row < positions.Length; row++)
    {
      positions[row].Value += velocities[row].Value;
    }
  }
}
```

A complete program that combines a query with a command buffer is on the
[command buffers](Command-Buffers.md) page. A query can also [answer questions](#counting-and-finding) and
[change all of its entities](#changing-every-entity) without a loop.

## Selection and access

- `All<T>`, `Any<T>` and `None<T>` select archetypes; `Read<T>` and `Write<T>` declare data access and also
  require the component. Tags can filter but cannot be accessed. Declaring the same component as both read
  and write is rejected.
- [Optional components](#optional-components), [change filters](#change-filters), and
  [components that can be disabled](#components-that-can-be-disabled) refine the selection further.
- An entity that was destroyed and still has [cleanup components](Cleanup-Components.md#finding-what-to-release) is
  selected by the queries that require one of them. A query that requires nothing selects only living entities.
- [Lookups](#lookups) authorize access to a component of any entity, not only of the selected ones.
- A chunk only hands out spans for declared components: `Write<T>` on a read-only declaration is rejected,
  and `PreparedQuery.Read()` is rejected for a plan that declares writes. Access is never elevated.
- `Prepare()` builds the plan once. Archetypes created before or after preparation are bound when they are
  published, so later structural changes never require rebuilding the query.

## Traversal

- Traversal order across chunks and rows is unspecified. Do not rely on entity order.
- A query scope is an ordinary access acquisition: `Read()` is shared, `Write()` is exclusive, and both block
  structural changes. Spans and `Entities` belong to the current chunk of an active scope; never keep them
  after the scope ends.
- A scope can also hand its chunks to several threads with `ForEachParallel`, when the runtime was lent a
  worker pool; see [parallel systems](Parallel-Systems.md#by-hand).

## Column handles

`chunk.Read<T>()` and `chunk.Write<T>()` look the type up on every call. A handle resolves the column once:

```csharp
var positionColumn = movement.Column<Position>();
var velocityColumn = movement.Column<Velocity>();

using (var scope = movement.Write())
{
  foreach (var chunk in scope)
  {
    var positions = chunk.Write(positionColumn);
    var velocities = chunk.Read(velocityColumn);
    // ...
  }
}
```

- `PreparedQuery.Column<T>()` fails when `T` has no declared access in the query.
- A handle is only valid with chunks of the query that created it. A foreign or default handle, or `Write`
  with a handle of a read-only column, is rejected.
- A handle does not extend any borrow lifetime; the spans follow the traversal rules above.
- The typed overloads remain available. Generated [system runners](Systems-and-Modules.md) use handles.

## Buffers

A [buffer](Buffers.md) is declared with the same terms as a component, and read through members of its own:
`chunk.ReadBuffers<T>()`, `chunk.WriteBuffers<T>()`, `chunk.ReadBufferLookup<T>()`, and `chunk.WriteBufferLookup<T>()`,
by type or with the handles of `PreparedQuery.Buffers<T>()` and `PreparedQuery.BufferLookup<T>()`. It cannot be
optional.

## Optional components

`OptionalRead<T>()` and `OptionalWrite<T>()` authorize access to a component without requiring it. Entities
with and without `T` are selected, and each chunk tells whether it has the column:

```csharp
var damage = world.Query().Write<Health>().OptionalRead<Shield>().Prepare();

using (var scope = damage.Write())
{
  foreach (var chunk in scope)
  {
    var health = chunk.Write<Health>();
    var shielded = chunk.TryRead<Shield>(out var shields); // false, with an empty span, without the column
    for (var row = 0; row < health.Length; row++)
    {
      health[row].Value -= shielded ? 10 - shields[row].Points : 10;
    }
  }
}
```

- `chunk.TryRead` and `chunk.TryWrite`, by type or by handle, return whether the chunk has the column.
  `chunk.Read` and `chunk.Write` of an optional component the chunk lacks throw. `chunk.Has<T>()` answers for
  any component, declared or not.
- `OptionalWrite<T>` makes the query need `Write()`, like `Write<T>`.
- A component cannot be declared both required and optional, an optional component cannot be excluded with
  `None<T>`, and tags cannot be optional: they have no data.

## Lookups

`ReadLookup<T>()` and `WriteLookup<T>()` authorize access to `T` of any entity of the World. The selection does not
change. Each chunk hands the lookup out:

```csharp
var harvest = world.Query().Read<Harvesting>().WriteLookup<ResourceNode>().Prepare();
var nodeLookup = harvest.Lookup<ResourceNode>();

using (var scope = harvest.Write())
{
  foreach (var chunk in scope)
  {
    var work = chunk.Read<Harvesting>();
    var nodes = chunk.WriteLookup(nodeLookup);
    for (var row = 0; row < work.Length; row++)
    {
      var node = nodes.Find(work[row].Target);
      if (node.HasValue)
      {
        node.Value.Remaining--;
      }
    }
  }
}
```

- `Has` and `Find` behave as [in a system](Systems-and-Modules.md#components-of-other-entities): an entity that is
  not alive, belongs to another World, lacks the component, or has it disabled has no value.
- `chunk.ReadLookup<T>()` and `chunk.WriteLookup<T>()` look the type up. `PreparedQuery.Lookup<T>()` resolves it
  once, and the handle is only valid with chunks of the query that created it.
- `WriteLookup<T>` makes the query need `Write()`, and also authorizes `chunk.ReadLookup<T>()`.
- `ReadLookup<T>` accepts a tag, for `Has`; `WriteLookup<T>` rejects it.
- `Prepare()` throws `ArgumentException` when a query declares `WriteLookup<T>` and also uses `T` as a column, an
  optional component, a change filter, or a read lookup, or `ReadLookup<T>` and also writes `T`. The result would
  depend on the order of the rows. `All<T>`, `Any<T>` and `None<T>` combine with either.
- A lookup and the references it returns must not be used after the scope ends.

## Change filters

`Changed<T>()` requires `T` and delivers only the chunks in which `T` was written since the previous traversal
of the same prepared query:

```csharp
var moved = world.Query().Read<Position>().Changed<Position>().Prepare();
```

- The first traversal sees everything. With several filters, one changed component is enough.
- The unit is the chunk and the component, never the entity: one written entity delivers its whole chunk.
- **Asking for write access is the change.** Values are not compared. These count:
  - a write span of a chunk (`Write<T>`, `TryWrite<T>`, by type or by handle), which includes every `ref`
    column and every present `OptionalWrite<T>` of a [system](Systems-and-Modules.md), in each chunk it visits;
  - `Find` of a `WriteLookup<T>`, when it finds the component, in the chunk of the entity it was given;
  - `WriteBuffers<T>` of a chunk, and `TryFind` of a `WriteBufferLookup<T>`, when it finds the [buffer](Buffers.md);
  - `Get<T>`, `Set<T>`, and `GetBuffer<T>` through `World.Write()`;
  - `Set` of a [command buffer](Command-Buffers.md), at playback;
  - enabling or disabling the component (see below).
- An entity that arrives in a chunk, by being created or moved there by `Add` or `Remove`, counts as a change
  of every component of that chunk. An entity that leaves does not mark the chunk it leaves. An entity that
  receives several components one `Add` at a time passes through intermediate archetypes and marks a chunk in
  each.
- Reading never counts, including reading through a write scope. [Resources](Resources.md) are not tracked.
- Each prepared query remembers its own last traversal, so two queries with the same definition are
  independent. The memory is updated when the traversal acquires access. Therefore a query does not see the
  writes of its own traversal, and a traversal interrupted by an exception still counts as done.
- This differs from Unity DOTS, where a system that writes the component it filters on sees its own writes on
  its next update.
- `Changed<T>()` of a tag is rejected, because a tag has no data, unless the tag can be disabled. Combined
  with `None<T>()` of the same component it is rejected in `Prepare()`.

## Components that can be disabled

A component or tag that implements [`IEnableableComponent`](Components-and-Storage.md#enabling-and-disabling)
can be disabled per entity without leaving the entity. For a query, a disabled component is an absent one,
decided row by row:

| Term                                          | Row in which `T` is disabled                    |
| --------------------------------------------- | ----------------------------------------------- |
| `Read<T>`, `Write<T>`, `All<T>`, `Changed<T>` | not selected                                    |
| `None<T>`                                     | selected                                        |
| `Any<T>`                                      | does not count as present                       |
| `OptionalRead<T>`, `OptionalWrite<T>`         | the component is treated as missing in that row |

- Archetypes are still selected by presence. As a consequence, `None<T>` of a type that can be disabled no
  longer excludes the archetypes that have `T`: it delivers their rows in which `T` is disabled. `None<T>` of
  any other type excludes the whole archetype, as before.
- **Spans stay whole.** They include the rows the query does not select, so a loop over them asks which rows
  count:

  ```csharp
  var unshielded = world.Query().Read<Health>().None<Shield>().Prepare();

  using (var scope = unshielded.Read())
  {
    foreach (var chunk in scope)
    {
      var health = chunk.Read<Health>();
      var rows = chunk.SelectedRows(); // taken once per chunk
      for (var row = 0; row < health.Length; row++)
      {
        if (rows.Contains(row))
        {
          // ...
        }
      }
    }
  }
  ```

- `chunk.SelectedRows()` returns the rows the query selects, as a `QueryRows`. For a query without terms that
  can be disabled it contains every row. `chunk.EnabledRows<T>()` returns the rows in which `T` is enabled,
  and none when the chunk lacks `T`; that is what an optional component needs.
- A `QueryRows` validates access once, when it is taken. Like a span, it belongs to the current chunk of an
  active scope and must not be kept after it. `Contains` rejects a row outside the chunk.
- `chunk.Matches(row)` and `chunk.IsEnabled<T>(row)` give the same answers one row at a time and validate
  access on every call. Prefer the per-chunk forms inside a loop.
- A chunk without any selected row is not delivered.
- `chunk.Count`, `chunk.Entities`, and `chunk.TryRead` do not depend on the state: a disabled component is
  still stored, so its span is there.

## Counting and finding

A prepared query answers three questions without a loop:

```csharp
var enemies = world.Query().All<Enemy>().Prepare();
var players = world.Query().All<Player>().Prepare();

int alive = enemies.Count();
bool cleared = enemies.IsEmpty();
Entity player = players.Single();
```

- The answer is what a traversal that began now would select, with [change filters](#change-filters) and
  [disabled components](#components-that-can-be-disabled).
- `Single` throws `InvalidOperationException` when the query selects no entity, and when it selects more than one. Ask
  `IsEmpty` first when there may be none.
- Asking does not count as a traversal. A change filter delivers the same chunks afterwards.
- A question works for a query that declares writes, because it hands out no component. It fails while the World is
  written or changed.
- A query that requires a [cleanup component](Cleanup-Components.md#finding-what-to-release) also counts the entities
  that await cleanup, and `Single` may return one.
- `IsEmpty` stops at the first selected entity. `Count` adds the number of entities of each chunk, and only looks at
  single entities when the query has a term that can be disabled.
- Inside a system, ask before the run and hand the answer over; see
  [answers of other queries](Systems-and-Modules.md#answers-of-other-queries).

## Changing every entity

`World.Destroy`, `Add`, `AddBuffer`, and `Remove` also take a prepared query, and change every entity it selects. This
complete `Program.cs` freezes the enemies that are not frozen yet, and destroys them all when the player leaves:

```csharp
using System;
using Roxy.Entities;

var runtime = new RuntimeBuilder().AddModule<GameModule>().Build();
using var world = runtime.CreateWorld();

var player = world.Create();
world.Add<Player>(player);
for (var index = 0; index < 1000; index++)
{
  var enemy = world.Create();
  world.Add(enemy, new Enemy { Health = 10 });
  if (index < 100)
  {
    world.Add(enemy, new Frozen { Seconds = 1 });
  }
}

var enemies = world.Query().All<Enemy>().Prepare();
var warm = world.Query().All<Enemy>().None<Frozen>().Prepare();
var frozen = world.Query().All<Frozen>().Prepare();

Console.WriteLine(warm.Count()); // 900
world.Add(warm, new Frozen { Seconds = 5 });
Console.WriteLine($"{warm.Count()} {frozen.Count()}"); // 0 1000

world.Remove<Frozen>(frozen);
Console.WriteLine($"{warm.Count()} {frozen.IsEmpty()}"); // 1000 True

world.Destroy(enemies);
Console.WriteLine(world.EntityCount); // 1
Console.WriteLine(world.Query().All<Player>().Prepare().Single() == player); // True

[Module]
public partial struct GameModule;

[Component]
public struct Enemy : IComponent
{
  public int Health;
}

[Component]
public struct Frozen : IComponent
{
  public float Seconds;
}

[Tag]
public readonly struct Player : IComponent
{
}
```

The entities are chosen once, before anything changes. Then the World ends as if the member that takes an `Entity` had
been called for each of them. **When one of them refuses the change, nothing changes at all:**

| Selected entity                       | `Destroy`                                                            | `Add`, `AddBuffer` of `T` | `Remove` of `T`                        |
| ------------------------------------- | -------------------------------------------------------------------- | ------------------------- | -------------------------------------- |
| Living, without `T`                   | destroyed                                                            | added                     | refused                                |
| Living, with `T`, enabled or disabled | destroyed                                                            | refused                   | removed                                |
| Living, with cleanup components       | [awaits cleanup](Cleanup-Components.md#when-the-entity-is-destroyed) | as above                  | as above                               |
| Awaiting cleanup, with `T`            | refused                                                              | refused                   | removed; the last one frees the entity |
| Awaiting cleanup, without `T`         | refused                                                              | refused                   | refused                                |

- A refusal is an `InvalidOperationException`. Let the query say which entities are meant: `None<Frozen>()` before
  adding, `All<Frozen>()` before removing, and `None<AwaitingCleanup>()` before destroying through a cleanup component.
- `None<T>()` also selects the entities in which `T` is disabled, and they still have it. While there is any, adding a
  `T` that can be disabled through such a query is refused.
- A query that selects nothing changes nothing, and that is not an error.
- Change filters count, and a change that succeeds is a traversal: the next one delivers only what changed after it.
- Each entity gets a copy of the value or of the elements. Components that stay keep their values, their
  [state](#components-that-can-be-disabled), and their [buffers](Buffers.md).
- These are structural changes. They fail while any access is active, and inside a system. What the query declares does
  not matter.

**When memory runs out,** a change throws `OutOfMemoryException` and leaves the World as it was. The query does not
remember it as a traversal either, so the same call can be repeated.

A change through a query is faster than recording a [command](Command-Buffers.md) for each entity, because it finds the
archetype once and moves entities that are next to each other together. While it runs, the entities that move take twice
their memory: the new chunks are allocated before the old ones are freed. [Benchmarks](Benchmarks.md) compare both.

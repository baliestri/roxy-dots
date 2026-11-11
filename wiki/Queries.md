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
[command buffers](Command-Buffers.md) page.

## Selection and access

- `All<T>`, `Any<T>` and `None<T>` select archetypes; `Read<T>` and `Write<T>` declare data access and also
  require the component. Tags can filter but cannot be accessed. Declaring the same component as both read
  and write is rejected.
- A chunk only hands out spans for declared components: `Write<T>` on a read-only declaration is rejected,
  and `PreparedQuery.Read()` is rejected for a plan that declares writes. Access is never elevated.
- `Prepare()` builds the plan once. Archetypes created before or after preparation are bound when they are
  published, so later structural changes never require rebuilding the query.

## Traversal

- Traversal order across chunks and rows is unspecified. Do not rely on entity order.
- A query scope is an ordinary access acquisition: `Read()` is shared, `Write()` is exclusive, and both block
  structural changes. Spans and `Entities` belong to the current chunk of an active scope; never keep them
  after the scope ends.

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

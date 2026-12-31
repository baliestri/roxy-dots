# Components and storage

## Components and tags

- A component is a struct marked with `[Component]` that implements `IComponent`. It must be `unmanaged` and
  relocatable by byte copy. There are no per-component construction, migration, destruction, or automatic
  `Dispose` hooks. To release something outside the World when an entity is destroyed, use a
  [cleanup component](Cleanup-Components.md).
- A tag is a struct marked with `[Tag]` that implements `IComponent` and declares no instance fields. Tags
  have presence only: use `Add`, `Remove`, and `Has`, not `Get` or `Set`.
- A component can also hold a list per entity instead of one value: see [buffers](Buffers.md).
- Either one can be a `record struct`, such as `public record struct Health(int Value) : IComponent;`.
- Pointer and handle lifetimes inside a component remain the application's responsibility; `unmanaged` alone
  does not prove safe ownership.
- With manual registration, the attributes express static intent and are not read at run time. With a
  [generated module](Systems-and-Modules.md), the generator reads them at build time and the
  [analyzers](Diagnostics.md) check the rules above.

## Runtime, registry, and Worlds

- A `RuntimeBuilder` registers concrete component types and closes an immutable registry when it builds a
  `Runtime`. Component IDs are local to that registry; they are not stable global or persistence IDs.
- A `Runtime` creates any number of Worlds. Worlds share registration metadata, not storage.
- **Dispose every World** deterministically, normally with `using`. It owns native payloads; do not depend on
  finalization. Disposal is rejected while any access is active, is idempotent afterward, and leaves only
  `Id` readable; storage and new access calls then throw `ObjectDisposedException`.

## Entities and structural changes

- An `Entity` is a transient handle bound to the World that created it. Stale handles and cross-World
  operations are rejected.
- `Create` starts with an empty composition; a [blueprint](#creating-with-components) starts with a whole set, and
  [`Clone`](Cloning.md) with that of another entity.
- `Add<T>(entity)` initializes data with `default(T)`, without calling a user-defined constructor;
  `Add(entity, in value)` supplies data explicitly.
- `Set` replaces an existing component and never adds one.
- Duplicate adds and missing removes or accesses fail rather than behaving as upserts.
- `Add`, `Remove`, `Create`, `Clone`, and `Destroy` are structural changes: they may move the entity to another chunk.
- `Destroy`, `Add`, `AddBuffer`, and `Remove` also take a prepared query, and change
  [every entity it selects](Queries.md#changing-every-entity) at once.
- `Destroy` leaves the [cleanup components](Cleanup-Components.md) of an entity until they are removed. The entity does
  not exist for `World.Exists` anymore, and `World.IsAwaitingCleanup` tells that it still has some.

## Creating with components

`Create` followed by `Add` moves the entity once per component. A blueprint describes the whole set once, and creates
entities directly where they end up:

```csharp
var colonist = world.Blueprint()
  .Add<Colonist>()                       // a tag
  .Add<Position>()                       // starts with zero bytes
  .Add(new Speed { Value = 4.6f })       // starts with this value
  .AddDisabled<Selected>()               // starts disabled
  .Prepare();

var one = colonist.Create();
var other = colonist.Create(new Position { Value = spawnPoint });
```

- `Prepare` finds the archetype, so keep the blueprint and use it again. It belongs to its World, does not change when
  the builder does, and fails after the World is disposed.
- `Create` takes up to four values, which replace the defaults of their components. A value for a tag, for a
  component outside the blueprint, or for a component that already got one fails, and nothing is created.
- `Prepare`, `Create`, and `CreateMany` are structural: they fail while any access is active. From a system, record the
  creation in a [command buffer](Command-Buffers.md#creating-with-components-in-one-step), which also creates the
  entity in one step.

`CreateMany` creates all the entities at once, and lets their values be filled in chunk by chunk:

```csharp
using (var created = colonist.CreateMany(10_000))
{
  foreach (var chunk in created)
  {
    var positions = chunk.Write<Position>();
    for (var row = 0; row < positions.Length; row++)
    {
      positions[row].Value = NextSpawnPoint();
    }
  }
}
```

- The entities exist with their defaults when `CreateMany` returns, so filling them in is optional. It creates all of
  them or, when it fails, none.
- A chunk shows only the new entities, through `Entities`, `Write<T>()`, and `WriteBuffers<T>()` for a
  [buffer](Buffers.md#creating-and-changing-with-commands), whose rows match. The order of chunks and
  rows is not specified.
- The scope holds exclusive access to the World until it is disposed. Do not use a span after that.

To start from an entity that exists, or from one with others that belong to it, [clone it](Cloning.md) instead.

## Enabling and disabling

A component or tag that implements `IEnableableComponent` instead of `IComponent` can be disabled per entity
without a structural change:

```csharp
[Component]
public struct Stunned : IEnableableComponent
{
  public float Seconds;
}

[Tag]
public struct Visible : IEnableableComponent;
```

```csharp
using (var write = world.Write())
{
  write.SetEnabled<Stunned>(entity, false);
}

using (var read = world.Read())
{
  var enabled = read.IsEnabled<Stunned>(entity); // false
  var present = read.Has<Stunned>(entity);       // true
}
```

- Nothing changes for whoever registers the type, by hand or through a module: the interface is all it takes.
- A component starts enabled when it is added, including when it is removed and added again.
- `SetEnabled` is on the write scope; `IsEnabled` is on the read and write scopes. Both fail when the entity
  lacks the component. A [command buffer](Command-Buffers.md) records the same change for later.
- Disabling moves nothing and erases nothing: `Has` and `Get` do not change, and the data stays readable and
  writable. The state follows the entity when it moves to another chunk.
- What changes is how [queries](Queries.md#components-that-can-be-disabled) and
  [systems](Systems-and-Modules.md) see the entity: for them, a disabled component is an absent one.
- The state costs one bit per entity, stored in the chunk; see
  [memory and observability](Memory-and-Observability.md#chunks).

## Access scopes

- `World.Read()` scopes are logically shared; `World.Write()` is exclusive per World.
- Structural changes and World disposal require no active scopes. Conflicts fail immediately.
- This compatibility model does **not** make a World thread-safe or authorize concurrent use.
- Borrowed refs and any derived spans belong to their acquisition. Never use them after that acquisition
  ends, including through a disposed wrapper copy, or across a structural change. Reacquire them in a new
  scope. A previously returned ref or span cannot enforce its own lifetime on every use.

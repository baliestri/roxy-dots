# Components and storage

## Components and tags

- A component is a struct marked with `[Component]` that implements `IComponent`. It must be `unmanaged` and
  relocatable by byte copy. There are no per-component construction, migration, destruction, or automatic
  `Dispose` hooks.
- A tag is a struct marked with `[Tag]` that implements `IComponent` and declares no instance fields. Tags
  have presence only: use `Add`, `Remove`, and `Has`, not `Get` or `Set`.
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
- `Create` starts with an empty composition. `Add<T>(entity)` initializes data with `default(T)`, without
  calling a user-defined constructor; `Add(entity, in value)` supplies data explicitly.
- `Set` replaces an existing component and never adds one.
- Duplicate adds and missing removes or accesses fail rather than behaving as upserts.
- `Add`, `Remove`, `Create`, and `Destroy` are structural changes: they may move the entity to another chunk.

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

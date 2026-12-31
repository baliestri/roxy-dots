# Snapshots

`WorldSnapshot` writes the entities, components, and resources of a World into a compact binary form, and
restores that form into another World: for saving a game, for rewinding a simulation, or for copying a World.
It uses no reflection, because components are unmanaged and are copied as they lie in memory.

The types are in the `Roxy.Entities.Serialization` namespace.

## Example

This complete `Program.cs` saves a World with a component that refers to another entity, restores it into a
second World, where the reference points at the restored entity:

```csharp
using System;
using System.Buffers;
using Roxy.Entities;
using Roxy.Entities.Serialization;

var runtime = new RuntimeBuilder()
  .AddModule<GameModule>()
  .Build();

using var source = runtime.CreateWorld();
var leader = source.Create();
source.Add(leader, new Health { Value = 100 });
var follower = source.Create();
source.Add(follower, new Health { Value = 40 });
source.Add(follower, new Follows { Target = leader });
source.SetResource(new Score { Points = 7 });

var buffer = new ArrayBufferWriter<byte>();
WorldSnapshot.Write(source, buffer);

using var target = runtime.CreateWorld(); // must be empty
WorldSnapshot.Read(target, buffer.WrittenSpan);

Console.WriteLine(target.EntityCount);   // 2
Console.WriteLine(target.Exists(leader)); // False: the old handle names the source World

// The restored follower is found through a query; its Follows names the target World.
var followed = default(Entity);
var follows = target.Query().Read<Follows>().Prepare();
using (var read = follows.Read())
{
  foreach (var chunk in read)
  {
    followed = chunk.Read<Follows>()[0].Target;
  }
}

using (var scope = target.Read())
{
  Console.WriteLine(scope.Get<Health>(followed).Value); // 100
  Console.WriteLine(scope.Resource<Score>().Points);    // 7
}

[Module]
[RegistersResource<Score>("Score")] // only registered resources are saved
public partial struct GameModule;

[Component]
public struct Health : IComponent
{
  public int Value;
}

[Component]
public struct Follows : IComponent
{
  public Entity Target;
}

public struct Score
{
  public int Points;
}
```

## Writing

- `WorldSnapshot.Write(world, destination, options)` writes into an `IBufferWriter<byte>` or a `Stream`. The
  `Stream` overload builds the whole snapshot in memory first and then writes it.
- Writing takes read access to the World: it can run while read scopes are active, and fails with
  `InvalidOperationException` while a write scope is, or while a run holds write access.
- A snapshot holds:
  - the table of entity slots, with every generation and the list of free slots, so that restored entities keep
    their index and generation, and entities created afterwards reuse the same slots in the same order;
  - for each archetype that has entities, its components and the rows of its chunks: the entities, the bytes of
    every component column, the length and the elements of every [buffer](Buffers.md), and which rows have each
    [enableable component](Queries.md) enabled;
  - the entities that were destroyed and
    [still have cleanup components](Cleanup-Components.md#after-restoring-a-snapshot), with these components;
  - the change version of the World and of each column, so that change filters behave the same after a
    restore;
  - unless `IncludeResources` is false, the resources registered with `[RegistersResource<T>]` on a module or with
    `RuntimeBuilder.RegisterResource`.
- Components are written as the bytes they occupy in memory, with no conversion. A pointer or a handle inside
  a component is written as a number; an `Entity` is the one handle that is mapped on restore.

## Restoring

- `WorldSnapshot.Read(target, source, options)` reads from a `ReadOnlySpan<byte>` or a `Stream`, and fills
  `target`.
- The target must be empty: a World in which no entity was ever created, and that holds no resource unless
  `IncludeResources` is false. Otherwise `Read` throws `InvalidOperationException`. Restoring takes structural
  access, so no scope may be active.
- The target may belong to another Runtime, as long as its registrations match; see below.
- Restored entities keep their index and generation, and take the `World.Id` of the target. Handles kept from
  the source World name the source, so the target reports them as not existing. Find restored entities through
  a [query](Queries.md), or keep references to them inside components, which are mapped.
- A restore that fails partway can leave the target partly filled. Dispose it and restore into a new World.

## Matching components and resources

- A component is matched by its display name, the name given when it was registered, and must have the same
  size and be a tag, or be enableable, in both. Registration order does not matter, and the target may register
  components the snapshot does not use.
- A [buffer](Buffers.md) is matched by the size and the layout hash of its element. Its inline capacity can differ. A
  component does not become a buffer, or the other way around, even with the same name and size.
- Components registered by a [module](Systems-and-Modules.md) take the full name of their type, namespace
  included, as display name. Renaming a component type or moving it to another namespace makes older snapshots
  fail to restore, unless its former name is declared; see [Older snapshots](#older-snapshots).
- Components registered by a module also carry a layout hash, computed when the module is generated from the
  name, type and order of every instance field, fields of nested structs included, and from `StructLayout` and
  `FieldOffset`. Reordering, renaming or retyping a field changes the hash even when the size stays the same,
  and the restore fails instead of putting the old bytes into the new layout. Renaming or moving a nested
  struct or an enum keeps the hash, since its bytes mean the same; so does adding a method or a property
  without a backing field. Layout attributes of a type from another assembly are not seen.
- A component registered by hand has no hash unless one is given, with
  `RuntimeBuilder.RegisterComponent<T>(displayName, layoutHash)`; resources take one the same way, with
  `RegisterResource<T>(displayName, layoutHash)`, or from the module that lists them. Any nonzero value that
  changes when the bytes change will do, such as a version number you raise by hand. Zero means no hash: the
  check is skipped when either the snapshot or the target has none, so only the size is compared, as before.
- Writing fails with `InvalidOperationException` when two component types share one display name.
- Resources are saved only when they are registered, with `[RegistersResource<T>("name")]` on a module or with
  `RuntimeBuilder.RegisterResource<T>(displayName)`.
  A resource set on the World without that registration is left out of the snapshot without an error. On
  restore, every resource in the snapshot must be registered in the target under the same name and with the
  same size, or be declared as below.
- An error in the schema throws `InvalidOperationException` naming the component or resource, with the size and the
  layout hash it was saved with. A snapshot that is truncated, has extra bytes at the end, or is not a snapshot
  throws `InvalidDataException`.

## Older snapshots

When a component or a resource is renamed, changes its fields, or is removed, snapshots written before stop matching
it. Declare what happened, and they are restored again. Nothing changes in the snapshot or in how it is written.

| What changed        | With a module                                                                      | With `RuntimeBuilder`                               |
| ------------------- | ---------------------------------------------------------------------------------- | --------------------------------------------------- |
| The name            | `[FormerName("...")]` on the type                                                  | `RenameComponent<T>(formerName)`                    |
| The fields          | `[FormerName("...")]` on a copy of the old struct that implements `IMigratesTo<T>` | `MigrateComponent<TOld, T>(formerName, layoutHash)` |
| It no longer exists | `[DropsComponent("...")]` on the module                                            | `DropComponent(formerName)`                         |

All three apply to [buffers](Buffers.md), whose elements are converted one by one. A rename and a drop also apply to tags. For resources there are `[DropsResource]`, `RenameResource`, `MigrateResource`,
and `DropResource`, and `[FormerName]` is the same.

### With a module

Suppose version 1 of a game was released with these types:

```csharp
namespace Game;

[Module]
[RegistersResource<Score>("score")]
[RegistersResource<Weather>("weather")]
public partial struct GameModule;

[Component] public struct Health : IComponent { public int Value; public Entity LastHitBy; }
[Component] public struct Velocity : IComponent { public float Value; }
[Component] public struct Mana : IComponent { public int Value; }
[Tag] public struct Hero : IComponent;
public struct Score { public int Points; }
public struct Weather { public float Rain; }
```

In version 2, `Health` and `Score` have other fields, `Velocity` is now `Speed`, `Hero` moved to another namespace, and
`Mana` and `Weather` are gone:

```csharp
using Roxy.Entities;
using Roxy.Entities.Serialization;

namespace Game
{
  [Module]
  [RegistersResource<Score>("score")]
  [DropsComponent("Game.Mana")]
  [DropsResource("weather")]
  public partial struct GameModule;

  [Component]
  public struct Health : IComponent
  {
    public int Current;
    public int Max;
    public Entity LastHitBy;
  }

  [FormerName("Game.Health")] // the name did not change, but the fields did
  public struct HealthV1 : IMigratesTo<Health>
  {
    public int Value;
    public Entity LastHitBy;

    public readonly Health Migrate() => new() { Current = Value, Max = 100, LastHitBy = LastHitBy };
  }

  [Component]
  [FormerName("Game.Velocity")]
  public struct Speed : IComponent
  {
    public float Value;
  }

  public struct Score
  {
    public long Points;
  }

  [FormerName("score")]
  public struct ScoreV1 : IMigratesTo<Score>
  {
    public int Points;

    public readonly Score Migrate() => new() { Points = Points };
  }
}

namespace Game.Units
{
  [Tag]
  [FormerName("Game.Hero")]
  public struct Hero : IComponent;
}
```

`WorldSnapshot.Read` needs nothing else. Keep the declarations for as long as saves of version 1 have to load.

- **The former name** is the one in the snapshot: for a component or tag of a module, the full name its type had, and
  for a resource, the name it was registered with. The error of a restore without the declaration shows it.
- **The old struct** has the same fields as before, with the same names, types, and order, and the same layout
  attributes. Its own name does not matter, and it is not a component. The module computes the hash from its fields, so
  one that was not copied exactly does not match, and the restore fails.
- A type that had several names takes one `[FormerName]` for each. On a generic component, the name includes the type
  arguments, such as `Game.Box<int>`.
- A struct that the module cannot use is reported as [ROXY0009](diagnostics/ROXY0009.md), and an old struct without a
  former name as [ROXY0010](diagnostics/ROXY0010.md).

### With RuntimeBuilder

Types registered by hand use the methods of `RuntimeBuilder`, before or after the registrations. They also work next to
a module, for instance for a private struct. A migration takes the hash that the old type was registered with. This
complete `Program.cs` writes a snapshot with the types of version 1 of a game and restores it with those of version 2:

```csharp
using System;
using System.Buffers;
using Roxy.Entities;
using Roxy.Entities.Serialization;

const ulong HealthLayout1 = 1; // any nonzero value that changes when the fields change
const ulong HealthLayout2 = 2;

// Version 1 of the game.
var version1 = new RuntimeBuilder()
  .RegisterComponent<HealthV1>("Health", HealthLayout1)
  .RegisterComponent<Speed>("Velocity")
  .RegisterComponent<Mana>("Mana")
  .Build();
using var source = version1.CreateWorld();
var hero = source.Create();
source.Add(hero, new HealthV1 { Value = 40 });
source.Add(hero, new Speed { Value = 3 });
source.Add(hero, new Mana { Value = 9 });

var save = new ArrayBufferWriter<byte>();
WorldSnapshot.Write(source, save);

// Version 2: Health has a maximum, Velocity became Speed, and Mana is gone.
var version2 = new RuntimeBuilder()
  .RegisterComponent<Health>("Health", HealthLayout2)
  .RegisterComponent<Speed>("Speed")
  .MigrateComponent<HealthV1, Health>("Health", HealthLayout1)
  .RenameComponent<Speed>("Velocity")
  .DropComponent("Mana")
  .Build();
using var target = version2.CreateWorld();
WorldSnapshot.Read(target, save.WrittenSpan);

using var heroes = target.Query().Read<Health>().Read<Speed>().Prepare().Read();
foreach (var chunk in heroes)
{
  var health = chunk.Read<Health>()[0];
  Console.WriteLine($"{health.Current}/{health.Max}"); // 40/100
  Console.WriteLine(chunk.Read<Speed>()[0].Value);     // 3
}

[Component]
public struct HealthV1 : IComponent, IMigratesTo<Health> // IComponent only because version 1 is in this file too
{
  public int Value;

  public readonly Health Migrate() => new() { Current = Value, Max = 100 };
}

[Component]
public struct Health : IComponent
{
  public int Current;
  public int Max;
}

[Component]
public struct Speed : IComponent
{
  public int Value;
}

[Component]
public struct Mana : IComponent
{
  public int Value;
}
```

### Rules

- **The hash** given to a migration can be zero when it is unknown, and then only the size is compared. For a component
  that a module registered, the error of a restore without the migration shows the hash.
- **Several old versions** each convert straight to the current type. An old `Migrate` can build the next version and
  return its `Migrate()`.
- **Entities** can be copied from the old value as they are. They still name the source World inside `Migrate`, and are
  mapped afterwards by what is registered for the current type.
- **A dropped component** leaves its entities, even one that had nothing else. A dropped name cannot be in use:
  `Build` fails when it is also registered, renamed, or migrated.
- **A component that can be disabled** keeps the state of each entity. If the old one could not be, it starts enabled;
  if only the old one could, the state is discarded.
- Restored columns keep their change versions, so converting does not count as a change.
- The compiler warns that nothing assigns the fields of an old struct that is not `public` (`CS0649`). Make it
  `public`, or suppress the warning on it.

### Which type is chosen

A saved component is compared with the type registered under its name, the types renamed from it, and the migrations
declared for it. The size, whether it is a tag or a buffer, and whether it can be disabled must match, except that a
migration only compares the size and whether it is a buffer.

1. An equal layout hash decides, in that order.
2. Without one, the only candidate left is taken: the size may be enough when a side has no hash.
3. If several are left, the restore fails and names them. `withoutHash: true`, or `WithoutHash = true` on
   `[FormerName]`, makes a migration take the snapshots that have no hash. `Build` refuses it when the current type is registered under the same name, with the
   same size, and without a hash, because the runtime would then convert its own snapshots.
4. With no candidate, a dropped name is skipped, and anything else fails.

A change that the fields do not show, such as a new unit, keeps the hash, so an old value is read as it is. Rename the
field to give the new layout another hash.

### Splitting or joining components

A migration sees one value and gives one value. To do more, keep the old component registered under another name,
declare its former one, and convert it after the restore with ordinary queries:

```csharp
builder
  .RegisterComponent<HealthV1>("HealthV1", HealthLayout1)
  .RenameComponent<HealthV1>("Health"); // Health itself may be registered under that name with another layout
```

With a module, `[Component]` and `[FormerName("Game.Health")]` on `HealthV1` do the same. Then read `HealthV1`, add the new components, and remove it, for instance through a
[command buffer](Command-Buffers.md). The same works for a tag that gained data, which has no value to convert.

## Entities inside components

A restored entity keeps its index and generation, but belongs to another World. An `Entity` stored in a component
or a resource is therefore mapped while the data is restored: if it names the source World, it now names the
target.

- **Generated modules** map every `Entity` in the components they register and in the resources listed with
  `[RegistersResource<T>("name")]`: private fields, nested structs, inline arrays, and `Entity?` included. A handle
  they cannot reach is reported as [ROXY0008](diagnostics/ROXY0008.md).
- **Types registered by hand** are mapped by a function given to the builder, for a component or a resource:

  ```csharp
  builder.RegisterResource<Selection>("Selection")
    .MapEntityReferences<Selection>(static (ref Selection selection, EntityReferenceMap map) =>
      selection.Current = map.Map(selection.Current));
  ```

  It may come before or after the registration. Several functions for one type all run. The function must only replace
  handles with the result of `Map`: [command buffers](Command-Buffers.md#referring-to-a-deferred-entity) run it too, on
  values that hold references to deferred entities, and from several threads at once in parallel systems. So does
  [cloning](Cloning.md#what-belongs-to-an-entity), to find the entities that belong to one and to name their copies.

- A handle to an entity destroyed before the snapshot keeps its old generation, so it still names nothing.
- [Hierarchies](Hierarchies.md#snapshots) are handles inside components too, and are restored with them.
  `default` and handles of a third World are left alone.
- `SnapshotOptions.MapEntityReferences = false` leaves every handle as it was saved.

World ids restart at 1 in each process, so a handle that was not mapped can still work by coincidence when a save
is loaded by a new process. Test a restore into a second World.

### Remapping by hand

`SnapshotOptions.EntityRemapper` takes an `IEntityRemapper`, which sees the raw bytes before anything is mapped. It
suits data that no function by type can describe:

- `RemapComponent` is called once for each chunk column of each component, with the component's display name,
  the column's bytes, the number of values, and the size of one value, before the target can see them. A renamed or
  migrated component has its current name and layout by then, and a dropped one is not seen. For a buffer, it is called
  once for each one that is not empty, with its elements as the values.
- `RemapResource` is called once for each resource, with its bytes.
- Both receive the source and target World ids. Index and generation need no change.
- Afterwards, the handles it left on the source World are mapped as above, unless `MapEntityReferences` is false.

## Format and compatibility

- A snapshot starts with `ROXY` and a format version. This release writes version 3, which adds buffers, and still
  reads version 2, which has none, and version 1, written by Roxy 1.0, without comparing hashes. Any other version
  throws `InvalidDataException`, so an older release does not read a snapshot of this one.
- A release without [cleanup components](Cleanup-Components.md) reads version 3 only while no entity awaited cleanup.
  With one, it throws `InvalidOperationException`, because `Roxy.Entities.AwaitingCleanup` is not registered there.
- Counts and names are little-endian and UTF-8. Component and resource bytes are in the memory layout of the
  machine that wrote them; every [supported platform](Getting-Started.md#requirements) is little-endian, so
  snapshots move between them when the types have the same layout.
- A snapshot is not encrypted or signed. Restoring checks counts, indices, and the lengths of buffers, but takes
  whatever component bytes it contains; restore only snapshots from a source you trust.

## Memory

- After warm-up, writing a snapshot into an `IBufferWriter<byte>` that is cleared and reused allocates no
  managed memory; tests measure it.
- The `Stream` overloads and restoring allocate managed memory.
- Each chunk of the source that holds entities becomes one chunk of the target with the same rows, in the same
  order. It becomes several when its rows no longer fit in one, because a component grew or because components that
  can be disabled were registered in another order. Empty chunks are not saved.
- [Benchmarks](Benchmarks.md) measure writing and restoring per entity.

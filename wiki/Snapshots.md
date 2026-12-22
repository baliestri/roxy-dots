# Snapshots

`WorldSnapshot` writes the entities, components, and resources of a World into a compact binary form, and
restores that form into another World: for saving a game, for rewinding a simulation, or for copying a World.
It uses no reflection, because components are unmanaged and are copied as they lie in memory.

The types are in the `Roxy.Entities.Serialization` namespace.

## Example

This complete `Program.cs` saves a World with a component that refers to another entity, restores it into a
second World, and patches the reference so that it points into the new World:

```csharp
using System;
using System.Buffers;
using System.Runtime.InteropServices;
using Roxy.Entities;
using Roxy.Entities.Serialization;

var runtime = new RuntimeBuilder()
  .AddModule<GameModule>()
  .RegisterResource<Score>("Score") // only registered resources are saved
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
WorldSnapshot.Read(target, buffer.WrittenSpan, new SnapshotOptions { EntityRemapper = new FollowsRemapper() });

Console.WriteLine(target.EntityCount);   // 2
Console.WriteLine(target.Exists(leader)); // False: the old handle names the source World

// The restored follower is found through a query; its Follows was patched to name the target World.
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

public sealed class FollowsRemapper : IEntityRemapper
{
  public void RemapComponent(string displayName, Span<byte> rawData, int count, int stride, ulong sourceWorldId,
    ulong targetWorldId)
  {
    if (displayName != "Follows") // a module registers a component under its full type name
    {
      return;
    }

    foreach (ref var follows in MemoryMarshal.Cast<byte, Follows>(rawData))
    {
      if (follows.Target.WorldId == sourceWorldId)
      {
        // Entity has no public constructor: its first field, WorldId, is rewritten in place.
        MemoryMarshal.Write(MemoryMarshal.AsBytes(new Span<Follows>(ref follows)), targetWorldId);
      }
    }
  }

  public void RemapResource(string displayName, Span<byte> rawData, ulong sourceWorldId, ulong targetWorldId)
  {
  }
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
    every component column, and which rows have each [enableable component](Queries.md) enabled;
  - the change version of the World and of each column, so that change filters behave the same after a
    restore;
  - unless `IncludeResources` is false, the resources registered with `RuntimeBuilder.RegisterResource`.
- Components are written as the bytes they occupy in memory, with no conversion. A pointer or a handle inside
  a component is written as a number; an `Entity` is the one handle that can be patched on restore.

## Restoring

- `WorldSnapshot.Read(target, source, options)` reads from a `ReadOnlySpan<byte>` or a `Stream`, and fills
  `target`.
- The target must be empty: a World in which no entity was ever created, and that holds no resource unless
  `IncludeResources` is false. Otherwise `Read` throws `InvalidOperationException`. Restoring takes structural
  access, so no scope may be active.
- The target may belong to another Runtime, as long as its registrations match; see below.
- Restored entities keep their index and generation, and take the `World.Id` of the target. Handles kept from
  the source World name the source, so the target reports them as not existing. Find restored entities through
  a [query](Queries.md), or keep references to them inside components and patch those.
- A restore that fails partway can leave the target partly filled. Dispose it and restore into a new World.

## Matching components and resources

- A component is matched by its display name, the name given when it was registered, and must have the same
  size and be a tag, or be enableable, in both. Registration order does not matter, and the target may register
  components the snapshot does not use.
- Components registered by a [module](Systems-and-Modules.md) take the full name of their type, namespace
  included, as display name. Renaming a component type or moving it to another namespace makes older snapshots
  fail to restore.
- Components registered by a module also carry a layout hash, computed when the module is generated from the
  name, type and order of every instance field, fields of nested structs included, and from `StructLayout` and
  `FieldOffset`. Reordering, renaming or retyping a field changes the hash even when the size stays the same,
  and the restore fails instead of putting the old bytes into the new layout. Renaming or moving a nested
  struct or an enum keeps the hash, since its bytes mean the same; so does adding a method or a property
  without a backing field. Fields of a type from another assembly are seen only as far as its public metadata.
- A component registered by hand has no hash unless one is given, with
  `RuntimeBuilder.RegisterComponent<T>(displayName, layoutHash)`; resources take one the same way, with
  `RegisterResource<T>(displayName, layoutHash)`. Any nonzero value that changes when the bytes change will do,
  such as a version number you raise by hand. Zero means no hash: the check is skipped when either the snapshot
  or the target has none, so only the size is compared, as before.
- Writing fails with `InvalidOperationException` when two component types share one display name.
- Resources are saved only when they are registered with `RuntimeBuilder.RegisterResource<T>(displayName)`.
  A resource set on the World without that registration is left out of the snapshot without an error. On
  restore, every resource in the snapshot must be registered in the target under the same name and with the
  same size.
- An error in the schema throws `InvalidOperationException` naming the component or resource. A snapshot that
  is truncated, has extra bytes at the end, or is not a snapshot throws `InvalidDataException`.

## Entities inside components

An `Entity` stored in a component or a resource keeps the World id of the source after a restore, so it no
longer refers to anything. `SnapshotOptions.EntityRemapper` takes an `IEntityRemapper` that rewrites those
handles while the data is restored:

- `RemapComponent` is called once for each chunk column of each component, with the component's display name,
  the column's bytes, the number of values, and the size of one value, before the target can see them.
- `RemapResource` is called once for each resource, with its bytes.
- Both receive the source and target World ids. Index and generation need no change, because restored entities
  keep theirs.
- `Entity` exposes `WorldId`, `Index`, and `Generation` but has no public constructor. Its layout is sequential,
  with `WorldId` first, so a remapper writes the target id over the first eight bytes of the handle, as in the
  example.

## Format and compatibility

- A snapshot starts with `ROXY` and a format version. This release writes version 2, which adds the layout
  hashes, and still reads version 1, written by Roxy 1.0, without comparing hashes. Any other version throws
  `InvalidDataException`.
- Counts and names are little-endian and UTF-8. Component and resource bytes are in the memory layout of the
  machine that wrote them; every [supported platform](Getting-Started.md#requirements) is little-endian, so
  snapshots move between them when the types have the same layout.
- A snapshot is not encrypted or signed. It checks counts and indices, but restores whatever component bytes it
  contains; restore only snapshots from a source you trust.

## Memory

- After warm-up, writing a snapshot into an `IBufferWriter<byte>` that is cleared and reused allocates no
  managed memory; tests measure it.
- The `Stream` overloads and restoring allocate managed memory.
- Each chunk of the source that holds entities becomes one chunk of the target with the same rows, in the same
  order. Empty chunks are not saved.
- [Benchmarks](Benchmarks.md) measure writing and restoring per entity.

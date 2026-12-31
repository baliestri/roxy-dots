<h1>
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/brand/logo-dark.png">
    <img src="docs/brand/logo-light.png" alt="Roxy DOTS" width="420">
  </picture>
</h1>

[![NuGet](https://img.shields.io/nuget/v/Roxy.Entities?logo=nuget&label=NuGet)](https://www.nuget.org/packages/Roxy.Entities)

**[Documentation](https://roxy.baliestri.dev/docs)** · [Changelog](https://roxy.baliestri.dev/changelog)

A data-oriented runtime for .NET, inspired by the philosophy of Unity DOTS and independent of any engine,
renderer, physics library, or game loop.

Roxy is not a game engine. It is the layer underneath one: entities, components, and systems stored and
processed the data-oriented way, in plain .NET. You decide when systems run and what happens around them, so it
can sit inside any .NET game framework or engine, or inside something that is not a game at all.

It is not affiliated with Unity.

> [!IMPORTANT]
> Roxy DOTS is not meant to replace Unity DOTS in a Unity project. If you are using Unity, use Unity DOTS, which is
> built for and integrated with that engine. Roxy is for .NET applications, frameworks, and engines outside Unity.

## What it is today

An ECS foundation, usable end to end:

- **Storage.** Entities are handles bound to a World. Components are unmanaged structs stored in native,
  structure-of-arrays chunks grouped by archetype. A blueprint creates entities, one by one or many at once, with all
  their components from the start. A buffer gives each entity a list of its own. A cleanup component stays when its
  entity is destroyed, until a system releases what it holds. An entity can be cloned, together with the ones that belong
  to it.
- **Queries.** Prepared once, they traverse chunks through spans, with read and write permissions declared up
  front and checked. They can take optional components, look up components of other entities, deliver only the
  chunks that changed, and skip components that are disabled without being removed. A query also counts its entities,
  finds the only one, and lets the World destroy or change all of them at once.
- **Command buffers.** Structural changes recorded as data during a traversal and applied later, in order,
  including the creation of entities, which the components recorded with them can refer to.
- **Resources.** One value per type owned by a World, outside its entities: what a singleton is elsewhere.
- **Generated systems.** A source generator turns a declared system into a typed runner, and registers an
  assembly's components through a module. It is optional; everything also works by hand.
- **Schedules.** Systems in ordered groups that the application runs with one call, when it wants; each group
  plays back the commands its systems recorded. A system can declare which systems it runs before and after,
  and the schedule orders each group accordingly. A group can run at the same time the systems that touch
  different data, with the same result as in sequence.
- **Parallel systems.** A system can declare that its chunks may run at the same time, on threads the
  application lends to the runtime. The run still ends when the call returns, and the commands it records
  reach their buffer in the order a single thread would have recorded them.
- **Hierarchies.** In a package of its own, entities have a parent, move with it, and are destroyed with it unless they
  ask to stay.
- **Jobs.** `IJob`, `IJobParallelFor`, `IJobParallelForBatch`, and `JobHandle` for scheduling
  zero-allocation parallel work outside of systems with explicit dependency chains on a `WorkerPool`.
- **Native collections & allocators.** `INativeAllocator`, `NativeAllocators.Persistent`, and
  `ArenaAllocator` for custom unmanaged memory ownership (including `Runtime.CreateWorld(INativeAllocator)`),
  alongside `NativeArray<T>`, `NativeList<T>`, `NativeHashMap<TKey, TValue>`, and `NativeQueue<T>` with
  job-safe deferred `Dispose(JobHandle)`.
- **Serialization and snapshots.** Versioned binary snapshots via `WorldSnapshot.Write` and
  `WorldSnapshot.Read` preserving entity indices, generations, free-list state, archetype SoA columns,
  enableable bitsets, change versions, and explicitly registered resources
  (`[RegistersResource<T>]`) across runtimes without reflection. Entity references inside components and
  resources are mapped to the restored World, and snapshots of older versions of a game are restored after a
  component or resource was renamed, changed, or removed.
- **Compile-time diagnostics.** Errors for declarations that break the contracts, warnings for concrete risks
  and costs, and automatic fixes where a modifier or an attribute is all that is missing.

Throughout: no reflection on hot paths, no assembly scanning, NativeAOT-compatible, and explicit access rules
instead of hidden global state. Windows (`win-x64`, `win-arm64`), Linux (`linux-x64`, `linux-arm64`), macOS
(`osx-arm64`), and WebAssembly (`browser-wasm`, with automatic single-threaded fallback in `WorkerPool`) are
supported.

## Design principles

Roxy grows one tested piece at a time. Correctness, memory ownership, and predictability come before
performance, and performance before convenience.

## A taste

```csharp
using System;
using System.Numerics;
using Roxy.Entities;

var runtime = new RuntimeBuilder().AddModule<GameModule>().Build();
using var world = runtime.CreateWorld();

var entity = world.Create();
world.Add(entity, new Position { Value = Vector3.Zero });
world.Add(entity, new Velocity { Value = new Vector3(1, 0, 0) });

// The runner is generated at build time: a typed loop over chunks, with no reflection or boxing.
var movement = MovementSystem.Prepare(world);
movement.Run(default, new DeltaTime { Seconds = 2 });

using var read = world.Read();
Console.WriteLine(read.Get<Position>(entity).Value.X); // 2

[Module]
public partial struct GameModule;

[Component]
public struct Position : IComponent
{
  public Vector3 Value;
}

[Component]
public struct Velocity : IComponent
{
  public Vector3 Value;
}

public struct DeltaTime
{
  public float Seconds;
}

[System]
public readonly partial struct MovementSystem : ISystem
{
  public void Execute(ref Position position, in Velocity velocity, [Input] in DeltaTime delta)
    => position.Value += velocity.Value * delta.Seconds;
}
```

## Getting started

Roxy needs the .NET SDK 10.0.405 or a later patch. Install it from
[NuGet](https://www.nuget.org/packages/Roxy.Entities) into a `net10.0` project, or a `net8.0` one with
[some limits](wiki/Getting-Started.md#target-frameworks):

```shell
dotnet add package Roxy.Entities
```

The package carries the source generator, analyzers, and code fixes, so no other reference is needed.
[Getting started](wiki/Getting-Started.md) walks through a first program.

### Hierarchies

[`Roxy.Entities.Transforms`](https://www.nuget.org/packages/Roxy.Entities.Transforms) attaches entities to a parent and
computes where they are in the world. See the [guide to hierarchies](wiki/Hierarchies.md):

```shell
dotnet add package Roxy.Entities.Transforms
```

### Godot

[`Roxy.Entities.Godot`](https://www.nuget.org/packages/Roxy.Entities.Godot) draws crowds of entities through one
`MultiMesh`, in Godot 4.4 or later. See the [Godot guide](wiki/Godot.md):

```shell
dotnet add package Roxy.Entities.Godot
```

### Stride

`Roxy.Entities.Stride` draws crowds of entities through one instanced model, in Stride 4.5. It is not on NuGet.org yet,
because Stride 4.5 is in beta. See the [Stride guide](wiki/Stride.md).

### MonoGame and FNA

These frameworks need no integration package: reference `Roxy.Entities` and use it from the `Game`. See the
[MonoGame and FNA guide](wiki/MonoGame.md).

### Building from source

Running the tests also needs the .NET 8 runtime, because the runtime tests cover both targets.

```powershell
dotnet build Roxy.slnx -c Release
dotnet test --solution Roxy.slnx -c Release -- --minimum-expected-tests 1
```

## Samples

Interactive WebAssembly mini-games showcasing `Roxy.Entities` are published live at
[baliestri.github.io/roxy-dots-samples](https://baliestri.github.io/roxy-dots-samples/) and maintained in the
[baliestri/roxy-dots-samples](https://github.com/baliestri/roxy-dots-samples) repository.

The same repository has a
[Godot project](https://github.com/baliestri/roxy-dots-samples/tree/develop/examples/Godot.Crowd) that draws a moving
crowd through `CrowdRenderer`, or with one Node per entity for comparison. With 50,000 entities, the median frame took
1.49 ms instead of 61.82 ms [on the machine we measured](wiki/Godot.md#compared-with-one-node-per-entity).

It also has crowds for other engines and frameworks:

- [Stride](https://github.com/baliestri/roxy-dots-samples/tree/develop/examples/Stride.Crowd), through `CrowdRenderer` or
  with one Stride entity per item
- MonoGame and FNA [in 2D](https://github.com/baliestri/roxy-dots-samples/tree/develop/examples/Sprite.Crowd), with
  `SpriteBatch`
- MonoGame and FNA [in 3D](https://github.com/baliestri/roxy-dots-samples/tree/develop/examples/Model.Crowd), with hardware
  instancing or one draw call per entity

## Documentation

[roxy.baliestri.dev](https://roxy.baliestri.dev/docs) has the documentation of every version, with search. It is made from
the [wiki](wiki/Home.md), which describes the code of this branch:

- [Getting started](wiki/Getting-Started.md)
- [Components and storage](wiki/Components-and-Storage.md)
- [Cleanup components](wiki/Cleanup-Components.md)
- [Cloning](wiki/Cloning.md)
- [Queries](wiki/Queries.md)
- [Command buffers](wiki/Command-Buffers.md)
- [Resources](wiki/Resources.md)
- [Systems and modules](wiki/Systems-and-Modules.md)
- [Schedules](wiki/Schedules.md)
- [Parallel systems](wiki/Parallel-Systems.md)
- [Jobs](wiki/Jobs.md)
- [Hierarchies](wiki/Hierarchies.md)
- [Native collections and allocators](wiki/Native-Collections.md)
- [Snapshots](wiki/Snapshots.md)
- [Godot](wiki/Godot.md)
- [Stride](wiki/Stride.md)
- [MonoGame and FNA](wiki/MonoGame.md)
- [Diagnostics](wiki/Diagnostics.md)
- [Memory and observability](wiki/Memory-and-Observability.md)
- [Benchmarks](wiki/Benchmarks.md)

## Contributing

See [CONTRIBUTING](CONTRIBUTING.md) for how to build, validate, and submit changes.

## The name

Roxy is named after Roxy Migurdia, a character from _Mushoku Tensei_. The logo shows her made of blocks.

## License

Roxy DOTS is released under the [zlib/libpng License](LICENSE.md).

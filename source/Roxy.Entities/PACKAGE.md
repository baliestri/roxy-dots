# Roxy.Entities

A data-oriented ECS runtime for .NET (`net10.0` and `net8.0`), inspired by the philosophy of Unity DOTS and
independent of any engine, renderer, physics library, or game loop.

Roxy is not a game engine. It is the layer underneath one: entities, components, and systems stored and processed
the data-oriented way, in plain .NET. You decide when systems run and what happens around them, so it can sit
inside any .NET game framework or engine, or inside something that is not a game at all.

It is not affiliated with Unity.

> **Using Unity?** Roxy DOTS is not meant to replace Unity DOTS in a Unity project. If you are using Unity, use
> Unity DOTS, which is built for and integrated with that engine. Roxy is for .NET applications, frameworks, and
> engines outside Unity.

## Install

```shell
dotnet add package Roxy.Entities
```

`Roxy.Entities` is a single, self-contained package targeting **`net10.0`** and **`net8.0`**. It includes the core
runtime together with its Roslyn source generator, compile-time analyzers (`ROXY` rules), and IDE code fixes under
`analyzers/dotnet/cs/`, without introducing Roslyn as a runtime dependency.

## Supported platforms

| Platform    | Runtime Identifiers        | Execution Modes                                                               |
| ----------- | -------------------------- | ----------------------------------------------------------------------------- |
| Windows     | `win-x64`, `win-arm64`     | JIT, NativeAOT (`IsAotCompatible`)                                            |
| Linux       | `linux-x64`, `linux-arm64` | JIT, NativeAOT (`IsAotCompatible`)                                            |
| macOS       | `osx-arm64`                | JIT, NativeAOT (`IsAotCompatible`)                                            |
| WebAssembly | `browser-wasm`             | Interpreter, Emscripten AOT (automatic single-threaded `WorkerPool` fallback) |

The table describes `net10.0`. The `net8.0` target supports the same platforms except WebAssembly, is
[temporary](https://roxy.baliestri.dev/docs/getting-started#target-frameworks), and still needs the .NET SDK 10.0.405 or a
later patch to build.

## What the package includes

- **Storage.** `Entity` handles bound to a `World`, with unmanaged `IComponent` structs and zero-size `[Tag]`
  markers stored densely in native, structure-of-arrays (SoA) chunks grouped by archetype. `EntityBlueprint` creates
  entities, one by one or many at once, with all their components from the start. A `[BufferElement]` gives each entity
  a list that grows on its own. An `ICleanupComponent` stays when its entity is destroyed, until a system releases what
  it holds and removes it. `World.Clone` copies an entity, and the ones its `ILinkComponent`s name.
- **Queries.** Prepared once and traversed over `Span<T>` / `ReadOnlySpan<T>` with explicit read and write
  permissions checked up front, optional components (`OptionalRead<T>` / `OptionalWrite<T>`),
  lookups of components of other entities (`ReadLookup<T>` / `WriteLookup<T>`), changed-chunk filters
  (`[WithChanged]`), and enableable component bitsets (`IEnableableComponent`). `Count`, `IsEmpty`, and `Single` answer
  without a loop, and `World.Destroy`, `Add`, `AddBuffer`, and `Remove` change every selected entity, or none when one
  of them refuses.
- **Command buffers.** Deferred structural changes (`Create`, `Clone`, `Destroy`, `Add`, `Set`, `Remove`, enable, disable)
  recorded as data during traversal and played back deterministically in order. A recorded component can refer to an
  entity that the same buffer creates (`Reference`).
- **Resources.** One value per type owned by a `World` outside its entities, injectable into systems via
  `[Resource]`.
- **Generated systems and modules.** `[System]` compiles a typed chunk runner with zero reflection or boxing, and
  `[Module]` generates component registration at build time. Both are optional; manual registration and
  hand-written queries remain fully supported.
- **Schedules and parallelism.** Ordered groups with `[RunBefore]` / `[RunAfter]` constraints, concurrent batches for
  non-conflicting systems, per-group command playback, and `[Parallel]` chunk execution across a `WorkerPool`
  with deterministic command staging.
- **Jobs, native collections, and snapshots.** `IJob`, `IJobFor`, `IJobParallelFor`, `IJobParallelForBatch`, and
  `JobHandle`; custom unmanaged memory via `INativeAllocator`, `NativeAllocators.Persistent`, and
  `ArenaAllocator`; `NativeArray<T>`, `NativeList<T>`, `NativeHashMap<TKey, TValue>`, and `NativeQueue<T>` with
  deferred `Dispose(JobHandle)`; and reflection-free binary `WorldSnapshot` serialization that
  maps entity references to the restored World and migrates snapshots of older versions of a game.
- **Compile-time diagnostics.** `ROXY` errors for contract violations, warnings for concrete safety or cost pitfalls
  (such as structural calls inside `Execute` or oversized components), and automatic declaration code fixes.

## Related packages

- [`Roxy.Entities.Transforms`](https://www.nuget.org/packages/Roxy.Entities.Transforms): parents, children, and world
  transforms.
- [`Roxy.Entities.Godot`](https://www.nuget.org/packages/Roxy.Entities.Godot): crowds in Godot C# projects.

## Quick start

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

## Schedules, resources, and command buffers

Systems can be organized into named groups that inject `World` resources and record structural mutations into the
group's `CommandBuffer`, which plays back automatically before the next group runs:

```csharp
using System;
using Roxy.Entities;

var runtime = new RuntimeBuilder().AddModule<SimulationModule>().Build();
using var world = runtime.CreateWorld();

var spawner = world.Create();
world.Add(spawner, new Spawner { Remaining = 2 });
world.SetResource(new DeltaTime { Seconds = 0.5f });

using var schedule = world.Schedule()
  .Group("Simulation", group => group
    .Add<SpawnSystem>()
    .Add(new MoveSystem(speed: 4f)))
  .Build();

schedule.Run();
schedule.Run();

Console.WriteLine(world.EntityCount); // 3 (1 spawner + 2 spawned entities)

[Module]
public partial struct SimulationModule;

[Component]
public struct Position : IComponent
{
  public float X;
}

[Component]
public struct Spawner : IComponent
{
  public int Remaining;
}

public struct DeltaTime
{
  public float Seconds;
}

[System]
public readonly partial struct SpawnSystem : ISystem
{
  public void Execute(ref Spawner spawner, CommandBuffer commands)
  {
    if (spawner.Remaining == 0)
    {
      return;
    }

    spawner.Remaining--;
    commands.Add(commands.Create(), new Position());
  }
}

[System]
public readonly partial struct MoveSystem(float speed) : ISystem
{
  public void Execute(ref Position position, [Resource] in DeltaTime delta)
    => position.X += speed * delta.Seconds;
}
```

## Documentation

[roxy.baliestri.dev](https://roxy.baliestri.dev/docs) has the documentation of every version, with search:

- [Getting started](https://roxy.baliestri.dev/docs/getting-started)
- [Components and storage](https://roxy.baliestri.dev/docs/components-and-storage)
- [Queries](https://roxy.baliestri.dev/docs/queries)
- [Command buffers](https://roxy.baliestri.dev/docs/command-buffers)
- [Resources](https://roxy.baliestri.dev/docs/resources)
- [Systems and modules](https://roxy.baliestri.dev/docs/systems-and-modules)
- [Schedules](https://roxy.baliestri.dev/docs/schedules)
- [Parallel systems](https://roxy.baliestri.dev/docs/parallel-systems)
- [Jobs](https://roxy.baliestri.dev/docs/jobs)
- [Hierarchies](https://roxy.baliestri.dev/docs/hierarchies)
- [Native collections and allocators](https://roxy.baliestri.dev/docs/native-collections)
- [Snapshots](https://roxy.baliestri.dev/docs/snapshots)
- [Diagnostics reference](https://roxy.baliestri.dev/docs/diagnostics)
- [Memory and observability](https://roxy.baliestri.dev/docs/memory-and-observability)
- [Benchmarks](https://roxy.baliestri.dev/docs/benchmarks)
- [Contributing](https://github.com/baliestri/roxy-dots/blob/main/CONTRIBUTING.md)

## License

Roxy DOTS is released under the [zlib/libpng License](https://github.com/baliestri/roxy-dots/blob/main/LICENSE.md).

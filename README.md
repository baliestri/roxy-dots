# Roxy DOTS

A data-oriented runtime for .NET, inspired by the Unity DOTS philosophy, but independent of engine, renderer, physics, or game loop.

Roxy is not a game engine. The current delivery is an ECS foundation: world-bound entity handles, explicit
component registration, native SoA chunks, immediate structural changes, scoped typed access, prepared queries
that traverse chunks through authorized spans, and command buffers that record structural changes for ordered
playback. Bootstrap is manual and does not require code generation or assembly scanning.

## Requirements

- Stable .NET SDK **10.0.403**, pinned by `global.json` with `rollForward: latestPatch` and previews disabled.
  Projects target `net10.0`; the SDK pin is not a reason to downgrade the target or SDK.
- Initial platform targets: Windows x64 and Linux x64.
- For NativeAOT on Windows: Visual Studio Build Tools with the **Desktop development with C++** workload,
  including the MSVC toolchain and Windows SDK. The Visual Studio environment scripts call `vswhere.exe`;
  if linking fails with `'vswhere.exe' is not recognized`, add
  `%ProgramFiles(x86)%\Microsoft Visual Studio\Installer` to `PATH` for that shell.
- For NativeAOT on Linux: `clang` and zlib development headers on the Linux host
  (`clang` and `zlib1g-dev` on Ubuntu, `clang` and `zlib` on Arch Linux).

## Build and validate

From the repository root in PowerShell on Windows:

```powershell
dotnet restore Roxy.slnx
dotnet build Roxy.slnx -c Release
dotnet test --project tests/Roxy.Entities.Tests/Roxy.Entities.Tests.csproj -c Release -- --minimum-expected-tests 1
dotnet run --project tests/Roxy.Entities.AotSmoke/Roxy.Entities.AotSmoke.csproj -c Release
dotnet publish tests/Roxy.Entities.AotSmoke/Roxy.Entities.AotSmoke.csproj -c Release -r win-x64 -o artifacts/aot/win-x64
& ./artifacts/aot/win-x64/Roxy.Entities.AotSmoke.exe
```

Tests use Microsoft.Testing.Platform, not VSTest. The standalone smoke has no xUnit dependency and uses only
the public API. It checks real native payloads, typed migrations, entity identity, access conflicts, and
disposal, then prepared queries over several chunks and command buffers recorded during a query and played
back afterwards, including a failing prefix, reset, counters, and payload release. It returns a nonzero exit
code on failure.

`tools/dev.ps1` wraps these sequences as named tasks; run `pwsh -NoProfile -File ./tools/dev.ps1 -List`.

After the same restore/build/test/JIT commands, publish and execute natively **on a Linux x64 host**:

```sh
dotnet publish tests/Roxy.Entities.AotSmoke/Roxy.Entities.AotSmoke.csproj -c Release -r linux-x64 -o artifacts/aot/linux-x64
./artifacts/aot/linux-x64/Roxy.Entities.AotSmoke
```

The storage workflow configures Windows and Linux jobs for build, tests, the JIT smoke, quick benchmarks, and
NativeAOT publish/run. The same sequence has been run locally on Windows x64 and on Linux x64 under WSL2
(Arch Linux, clang 23), from a clone of the repository inside the Linux file system, including native
publish and execution. The CI jobs themselves have not run yet. Cross-publishing from Windows is not a
substitute for running on Linux.

## Manual consumer example

Reference `source/Roxy.Entities/Roxy.Entities.csproj` from a `net10.0` console project using a
`ProjectReference` with the appropriate relative path. The complete `Program.cs` below builds a runtime,
mutates components, reads them back, and releases the entity's native payload:

```csharp
using System;
using System.Numerics;
using Roxy.Entities;

var runtime = new RuntimeBuilder()
  .RegisterComponent<Position>(nameof(Position))
  .RegisterComponent<Health>(nameof(Health))
  .RegisterTag<Player>(nameof(Player))
  .Build();
using var world = runtime.CreateWorld();
var entity = world.Create();
world.Add<Position>(entity);
world.Add<Health>(entity);
world.Add<Player>(entity);
using (var write = world.Write())
{
  write.Get<Position>(entity).Value = new Vector3(1, 2, 3);
  var health = new Health { Value = 42 };
  write.Set(entity, in health);
}

world.Remove<Player>(entity);
using (var read = world.Read())
{
  Console.WriteLine(read.Get<Position>(entity).Value); // <1, 2, 3> (culture-dependent formatting)
  Console.WriteLine(read.Get<Health>(entity).Value);   // 42
  Console.WriteLine(read.Has<Player>(entity));        // False
}

world.Destroy(entity);
Console.WriteLine(world.Exists(entity));                     // False
Console.WriteLine(world.GetStatistics().ActivePayloadBytes); // 0

[Component]
public struct Position : IComponent
{
  public Vector3 Value;
}

[Component]
public struct Health : IComponent
{
  public int Value;
}

[Tag]
public readonly struct Player : IComponent
{
}
```

`Create` starts with an empty composition. `Add<T>(entity)` initializes data with `default(T)`, without
calling a user-defined constructor; `Add(entity, in value)` supplies data explicitly. `Set` replaces an
existing component, never adds one. Tags have presence only: use `Add`, `Remove`, and `Has`, not `Get` or `Set`.
Duplicate adds and missing removes/accesses fail rather than behaving as upserts.

## Queries and commands example

With the same project setup, this complete `Program.cs` prepares a query, updates chunks through spans,
records structural changes during the traversal, and plays them back afterwards:

```csharp
using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using Roxy.Entities;

var runtime = new RuntimeBuilder()
  .RegisterComponent<Position>(nameof(Position))
  .RegisterComponent<Velocity>(nameof(Velocity))
  .RegisterComponent<Health>(nameof(Health))
  .RegisterTag<Player>(nameof(Player))
  .Build();
using var world = runtime.CreateWorld();

// Prepare once. Archetypes created later are bound to the query automatically.
var movement = world.Query().Write<Position>().Read<Velocity>().None<Player>().Prepare();

var entities = new Entity[3];
for (var index = 0; index < entities.Length; index++)
{
  entities[index] = world.Create();
  world.Add(entities[index], new Position { Value = Vector3.Zero });
  world.Add(entities[index], new Velocity { Value = new Vector3(index + 1, 0, 0) });
}

world.Add<Player>(entities[2]);

using var commands = world.CreateCommandBuffer(entities.Length, entities.Length * Unsafe.SizeOf<Health>());
using (var scope = movement.Write())
{
  foreach (var chunk in scope)
  {
    var ids = chunk.Entities;
    var positions = chunk.Write<Position>();
    var velocities = chunk.Read<Velocity>();
    for (var row = 0; row < positions.Length; row++)
    {
      positions[row].Value += velocities[row].Value;
      commands.Add(ids[row], new Health { Value = 100 }); // recorded now, applied later
    }
  }
}

// Structural changes run only after every scope is released.
var result = commands.Playback();
Console.WriteLine($"{result.Succeeded} {result.AppliedCount}"); // True 2

commands.Reset();
commands.Set(entities[0], new Health { Value = 50 });
commands.Add<Health>(entities[0]); // fails: Health is already present
commands.Destroy(entities[1]);     // never runs: the suffix after a failure is skipped
result = commands.Playback();
Console.WriteLine($"{result.AppliedCount} {result.FailedCommandIndex} {result.Error}"); // 1 1 ComponentAlreadyPresent
commands.Reset();

using (var read = world.Read())
{
  Console.WriteLine(read.Get<Position>(entities[0]).Value.X); // 1
  Console.WriteLine(read.Get<Health>(entities[0]).Value);     // 50
  Console.WriteLine(read.Has<Health>(entities[2]));           // False
}

Console.WriteLine(world.Exists(entities[1])); // True
var statistics = world.GetStatistics();
Console.WriteLine($"{statistics.CommandsRecorded} {statistics.CommandsExecuted}"); // 5 3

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

[Component]
public struct Health : IComponent
{
  public int Value;
}

[Tag]
public readonly struct Player : IComponent
{
}
```

## Query contracts

- `All<T>`, `Any<T>` and `None<T>` select archetypes; `Read<T>` and `Write<T>` declare data access and also
  require the component. Tags can filter but cannot be accessed. Declaring the same component as both read
  and write is rejected.
- A chunk only hands out spans for declared components: `Write<T>` on a read-only declaration is rejected,
  and `PreparedQuery.Read()` is rejected for a plan that declares writes. Access is never elevated.
- `Prepare()` builds the plan once. Archetypes created before or after preparation are bound when they are
  published, so later structural changes never require rebuilding the query.
- Traversal order across chunks and rows is unspecified. Do not rely on entity order.
- A query scope is an ordinary access acquisition: `Read()` is shared, `Write()` is exclusive, and both block
  structural changes. Spans and `Entities` belong to the current chunk of an active scope; never keep them
  after the scope ends.

## Command buffer contracts

- A buffer is bound to the World that created it and has a single producer. It is not thread-safe.
- Recording is allowed at any time, including inside read, write, and query scopes. It validates the World,
  the handle shape, the registered type, and that tags carry no value. Entity liveness and component
  presence are decided at playback, so stale handles and conflicting commands are recorded.
- Values are copied as a shallow snapshot of the struct bytes when recorded; later changes to the source do
  not affect the command, and pointers inside a component keep no ownership. `Add<T>` without a value
  zero-initializes data at playback without running a constructor. `Set` never adds or migrates.
- Capacities passed to `CreateCommandBuffer` and `EnsureCapacity` are absolute totals with a minimum of eight
  elements per array; they never shrink. `Reset` keeps capacity and clears the recorded commands and
  `LastResult`.
- `Playback()` requires no active access on the World and runs the commands in recorded order. It stops at the
  first failure: the applied prefix stays applied, the suffix never runs, and the `PlaybackResult` reports
  `AppliedCount`, `FailedCommandIndex`, `Error`, and its `Category` (semantic, resources, or unexpected).
  Out-of-memory during preparation is reported as `ResourceExhausted`; any other unexpected exception is
  recorded as `Unexpected` and rethrown.
- Completed or faulted buffers refuse playback and recording until `Reset`; there is no replay or resumption.
  Misuse such as conflicting access or a disposed World throws before playback starts and keeps the buffer
  recordable.
- Dispose buffers deterministically. Disposal is idempotent, works after the World is disposed, and leaves
  `State` and `LastResult` readable.

## Ownership and access contracts

- Components must implement `IComponent`, be `unmanaged`, and be relocatable by byte copy. There are no
  per-component construction, migration, destruction, or automatic `Dispose` hooks. Pointer/handle lifetimes
  remain the application's responsibility; `unmanaged` alone does not prove safe ownership.
- `[Component]` and `[Tag]` express static intent. This manual bootstrap registers concrete types explicitly;
  it does not reflect attributes or validate tag fields at runtime. Declare tags without instance fields.
- Each runtime closes an immutable component registry. Component IDs are local to that registry, not stable
  global or persistence IDs. Worlds share registration metadata, not storage. Entities are transient handles
  bound to their originating World; stale handles and cross-World operations are rejected.
- **Dispose every World** deterministically, normally with `using`. It owns native payloads; do not depend on
  finalization. Disposal is rejected while any access is active, is idempotent afterward, and leaves only
  `Id` readable; storage and new access calls then throw `ObjectDisposedException`.
- `Read` scopes are logically shared; `Write` is exclusive per World. Structural changes and World disposal
  require no active scopes. Conflicts fail immediately. This compatibility model does **not** make World
  thread-safe or authorize concurrent use.
- Borrowed refs and any derived spans belong to their acquisition. Never use them after that acquisition
  ends, including through a disposed wrapper copy, or across structural migration. Reacquire them in a new
  scope. A previously returned ref/span cannot enforce its own lifetime on every use.

## Memory, observability, and boundaries

Chunks use fixed 16 KiB native payloads with 64-byte-aligned bases and column starts. Empty chunks are freed
immediately. Compositions that cannot fit one entity are rejected rather than using larger payloads.
Structural preparation may grow managed metadata and allocate native payloads; neither `Create` nor migration
has a universal zero-allocation or constant-latency guarantee. Tests measure zero managed allocation for warm
scoped access, warm prepared query traversal over several chunks, recording into reserved buffer capacity, and
warm `Set` playback on existing entities; query traversal and `Set` playback are also checked for no native
allocation. That is not a claim about every operation: structural changes, expanding buffers, and structural
playback can allocate.

`World.GetStatistics()` reports live entities, allocated slots/pages, archetypes/chunks, active/retained/peak
native payload bytes, and payload growth events, plus `QueryPlanCount`, `QueryBindingCount`,
`QueryGrowthEvents`, `CommandsRecorded`, and `CommandsExecuted`. `CommandBuffer.GetStatistics()` reports
recorded count, capacities, payload bytes, buffer growth, and cumulative recorded/applied totals. Buffer arrays
are managed memory and never count as native payload. These are not exact managed-heap or system-allocator
overhead measurements. Read statistics before disposal; storage diagnostics are unavailable afterward.

## Benchmarks

```powershell
dotnet run --project benchmarks/Roxy.Entities.Benchmarks/Roxy.Entities.Benchmarks.csproj -c Release -- --quick
dotnet run --project benchmarks/Roxy.Entities.Benchmarks/Roxy.Entities.Benchmarks.csproj -c Release
```

The benchmarks compare prepared query traversal with an equivalent array baseline, random lookups with
sequential traversal, immediate structural changes, and command recording/playback. Each scenario validates a
checksum or final state and exits nonzero on divergence. Quick mode uses 1,025 entities and two samples; the
full mode includes chunk-capacity boundaries and one million entities, with seven samples after three warmups.
The project disables tiered compilation so the fixed warmups time optimized code; dynamic PGO is therefore not
reflected. Results are printed with their runtime, OS, and CPU context and are specific to that machine; they
are not performance targets, and CI never enforces timings.

## Boundaries

Systems, source generators, custom analyzers, jobs/scheduling, and public native collections are not
implemented in this delivery. The runtime provides no rendering, physics, or game loop.

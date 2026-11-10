# Roxy DOTS

A data-oriented runtime for .NET, inspired by the Unity DOTS philosophy, but independent of engine, renderer, physics, or game loop.

Roxy is not a game engine. The current delivery is an ECS storage foundation: world-bound entity handles,
explicit component registration, native SoA chunks, immediate structural changes, and scoped typed access.
Bootstrap is manual and does not require code generation or assembly scanning.

## Requirements

- Stable .NET SDK **10.0.403**, pinned by `global.json` with `rollForward: latestPatch` and previews disabled.
  Projects target `net10.0`; the SDK pin is not a reason to downgrade the target or SDK.
- Initial platform targets: Windows x64 and Linux x64.
- For NativeAOT on Windows: Visual Studio Build Tools with the **Desktop development with C++** workload,
  including the MSVC toolchain and Windows SDK.
- For NativeAOT on Linux: `clang` and zlib development headers on the Linux host
  (`clang` and `zlib1g-dev` on Ubuntu).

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

Tests use Microsoft.Testing.Platform, not VSTest. The standalone smoke has no xUnit dependency and checks
real native payloads, typed migrations, entity identity, access conflicts, and disposal. It returns a nonzero
exit code on failure.

After the same restore/build/test/JIT commands, publish and execute natively **on a Linux x64 host**:

```sh
dotnet publish tests/Roxy.Entities.AotSmoke/Roxy.Entities.AotSmoke.csproj -c Release -r linux-x64 -o artifacts/aot/linux-x64
./artifacts/aot/linux-x64/Roxy.Entities.AotSmoke
```

The storage workflow configures Windows and Linux build/test/NativeAOT jobs. Local validation has been
performed on Windows only; Linux execution is not yet verified. Cross-publishing from Windows is not a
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
has a universal zero-allocation or constant-latency guarantee. Warm, prepared scoped access is tested for zero
managed allocation; that is not a claim about every operation or native allocation.

`World.GetStatistics()` reports live entities, allocated slots/pages, archetypes/chunks, active/retained/peak
native payload bytes, and payload growth events. These are not exact managed-heap or system-allocator overhead
measurements. Read statistics before disposal; storage diagnostics are unavailable afterward.

Queries, `CommandBuffer`, systems, source generators, custom analyzers, jobs/scheduling, and public native
collections are not implemented in this delivery. The runtime provides no rendering, physics, or game loop.

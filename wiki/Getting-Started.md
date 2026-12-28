# Getting started

## Requirements

- .NET SDK **10.0.405** or a later patch of the same band. Projects target `net10.0` or,
  [temporarily](#target-frameworks), `net8.0`.
- Supported platforms:
  - Windows (`win-x64`, `win-arm64`), Linux (`linux-x64`, `linux-arm64`), and macOS (`osx-arm64`), under the
    JIT and under NativeAOT.
  - WebAssembly (`browser-wasm`), interpreted or with Emscripten AOT. `WorkerPool` falls back to a single thread
    automatically.
- NativeAOT publishing needs a native toolchain:
  - Windows: Visual Studio Build Tools with the **Desktop development with C++** workload. If linking fails
    with `'vswhere.exe' is not recognized`, add `%ProgramFiles(x86)%\Microsoft Visual Studio\Installer` to
    `PATH` for that shell.
  - Linux: `clang` and the zlib development headers (`clang` and `zlib1g-dev` on Ubuntu, `clang` and `zlib`
    on Arch Linux).
  - macOS: the Xcode command-line tools (`xcode-select --install`).
- WebAssembly publishing needs the `wasm-tools` workload (`dotnet workload install wasm-tools`).

### Older SDK bands

SDKs such as 10.0.116, packaged by Ubuntu, include an older compiler that cannot load the source generator. The build
shows warning `CS9057`, followed by errors about missing generated code. Install the SDK above, or add the newer
compiler to the project:

```xml
<ItemGroup>
  <PackageReference Include="Microsoft.Net.Compilers.Toolset" Version="5.9.0" PrivateAssets="all" />
</ItemGroup>
```

This workaround was tested with builds on 10.0.116. It is not a supported configuration.

## Target frameworks

| Target    | Support                                                              |
| --------- | -------------------------------------------------------------------- |
| `net10.0` | Every platform above, under the JIT, NativeAOT, and WebAssembly      |
| `net8.0`  | Desktop platforms above, under the JIT and NativeAOT; no WebAssembly |

The `net8.0` target exists for hosts that have not moved yet, such as Godot 4.4 to 4.7. .NET 8 left support on
2026-11-10, so the target is temporary and a future major version will remove it. Prefer `net10.0` when you can choose.

A `net8.0` project still needs the .NET SDK above to build, because the compilers of older SDKs cannot load the source
generator and the analyzers. Its default language version, C# 12, is enough.

## Referencing the runtime

Install the package from [NuGet](https://www.nuget.org/packages/Roxy.Entities) into a `net10.0` or `net8.0`
project:

```shell
dotnet add package Roxy.Entities
```

The package carries the source generator, the analyzers, and the code fixes under `analyzers/dotnet/cs`, so it
needs no other reference. The generator is only used by [generated systems and modules](Systems-and-Modules.md);
everything else works without it. The code fixes add the [automatic fixes](Diagnostics.md#automatic-fixes) an
IDE offers and have no effect on a build.

### From source

To work against a clone of the repository instead, reference the projects directly:

```xml
<ItemGroup>
  <ProjectReference Include="path/to/source/Roxy.Entities/Roxy.Entities.csproj" />
  <ProjectReference Include="path/to/source/Roxy.Entities.CodeAnalysis/Roxy.Entities.CodeAnalysis.csproj"
                    OutputItemType="Analyzer" ReferenceOutputAssembly="false" />
  <ProjectReference Include="path/to/source/Roxy.Entities.CodeAnalysis.CodeFixes/Roxy.Entities.CodeAnalysis.CodeFixes.csproj"
                    OutputItemType="Analyzer" ReferenceOutputAssembly="false" />
</ItemGroup>
```

The second reference loads the source generator and the analyzers, and the third the code fixes. Both are
optional in the same way as above.

## A first program

This complete `Program.cs` uses manual registration and no code generation. It builds a runtime, mutates
components, reads them back, and releases the entity's native payload:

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

## Where to go next

- [Components and storage](Components-and-Storage.md) for the rules behind this example.
- [Queries](Queries.md) to process many entities chunk by chunk.
- [Command buffers](Command-Buffers.md) to defer structural changes.
- [Systems and modules](Systems-and-Modules.md) to let the generator write the loops and the registration.

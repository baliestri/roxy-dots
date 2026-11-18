# Getting started

## Requirements

- .NET SDK **10.0.404** or a later patch of the same band. Projects target `net10.0`.
- Supported platforms: Windows x64 and Linux x64, under the JIT and under NativeAOT.
- NativeAOT publishing needs a native toolchain:
  - Windows: Visual Studio Build Tools with the **Desktop development with C++** workload. If linking fails
    with `'vswhere.exe' is not recognized`, add `%ProgramFiles(x86)%\Microsoft Visual Studio\Installer` to
    `PATH` for that shell.
  - Linux: `clang` and the zlib development headers (`clang` and `zlib1g-dev` on Ubuntu, `clang` and `zlib`
    on Arch Linux).

## Referencing the runtime

The package is not published to a feed yet. Until it is, reference the projects from source in a `net10.0`
project:

```xml
<ItemGroup>
  <ProjectReference Include="path/to/source/Roxy.Entities/Roxy.Entities.csproj" />
  <ProjectReference Include="path/to/source/Roxy.Entities.CodeAnalysis/Roxy.Entities.CodeAnalysis.csproj"
                    OutputItemType="Analyzer" ReferenceOutputAssembly="false" />
  <ProjectReference Include="path/to/source/Roxy.Entities.CodeAnalysis.CodeFixes/Roxy.Entities.CodeAnalysis.CodeFixes.csproj"
                    OutputItemType="Analyzer" ReferenceOutputAssembly="false" />
</ItemGroup>
```

The second reference loads the source generator and the analyzers. It is only needed for
[generated systems and modules](Systems-and-Modules.md); everything else works without it. The third adds the
[automatic fixes](Diagnostics.md#automatic-fixes) an IDE offers and has no effect on a build.

The `Roxy.Entities` package itself carries all of it under `analyzers/dotnet/cs`, so a package consumer
installs a single package and needs no other reference.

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

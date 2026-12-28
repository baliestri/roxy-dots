# Roxy.Entities.Godot

Draws crowds of [`Roxy.Entities`](https://www.nuget.org/packages/Roxy.Entities) entities in Godot C# projects through one
`MultiMesh` per crowd, without a Node per entity.

```shell
dotnet add package Roxy.Entities.Godot
```

| Godot      | Project target framework |
| ---------- | ------------------------ |
| 4.4 to 4.7 | `net8.0`                 |
| 4.8        | `net10.0`                |

Both need the .NET SDK 10.0.405 or a later patch to build. The package brings `Roxy.Entities` with it, including the source
generator and the analyzers.

- `InstanceTransform` is a component with the layout of Godot's 3D instance buffer.
- `GodotModule` registers it.
- `CrowdRenderer<TTag>` copies the transforms of every entity with the tag and uploads them, once per `Sync()`, with no
  managed allocations while its capacity is stable.

```csharp
var runtime = new RuntimeBuilder().AddModule<GodotModule>().AddModule<GameModule>().Build();
var world = runtime.CreateWorld();
var crowd = new CrowdRenderer<Walker>(world, multiMesh, initialCapacity: 10_000);

// Every frame, after the systems that write InstanceTransform:
crowd.Sync();
```

The [Godot guide](https://github.com/baliestri/roxy-dots/blob/main/wiki/Godot.md) has a complete Node, and covers ownership,
capacity, and limits.

This package is not affiliated with the Godot Engine project.

## License

Roxy DOTS is released under the [zlib/libpng License](https://github.com/baliestri/roxy-dots/blob/main/LICENSE.md).

# Roxy.Entities.Stride

Draws crowds of [`Roxy.Entities`](https://www.nuget.org/packages/Roxy.Entities) entities in Stride projects through one
instanced model per crowd, without a Stride entity per item.

It needs Stride 4.5, a `net10.0` project, and the .NET SDK 10.0.405 or a later patch to build. The package brings
`Roxy.Entities` with it, including the source generator and the analyzers.

- `InstanceTransform` is a component with the layout of the first twelve floats of a Stride `Matrix`.
- `StrideModule` registers it.
- `CrowdRenderer<TTag>` copies the transforms of every entity with the tag and uploads them, once per `Sync()`, with no
  managed allocations while its capacity is stable.

```csharp
var runtime = new RuntimeBuilder().AddModule<StrideModule>().AddModule<GameModule>().Build();
var world = runtime.CreateWorld();
var crowd = new CrowdRenderer<Walker>(world, game, modelComponent, initialCapacity: 10_000);

// Every frame, after the systems that write InstanceTransform:
crowd.Sync();
```

The [Stride guide](https://github.com/baliestri/roxy-dots/blob/main/wiki/Stride.md) has a complete script, and covers
ownership, capacity, and limits.

This package is not affiliated with the Stride project.

## License

Roxy DOTS is released under the [zlib/libpng License](https://github.com/baliestri/roxy-dots/blob/main/LICENSE.md).

# Roxy.Entities.Transforms

Parents, children, and world transforms for [`Roxy.Entities`](https://www.nuget.org/packages/Roxy.Entities). Entities move
with their parent and are destroyed with it, unless they ask to stay.

```shell
dotnet add package Roxy.Entities.Transforms
```

It targets `net10.0` and `net8.0`, is based on `System.Numerics`, and needs no engine. The .NET SDK 10.0.405 or a later patch
is needed to build. The package brings `Roxy.Entities` with it, including the source generator and the analyzers.

- `Parent` attaches an entity to another one. Adding, setting, and removing it are all there is to learn.
- `LocalTransform` is relative to the parent, and `WorldTransform` is computed from it, at any depth, only where something
  moved.
- `Child` lists the children of an entity, and `SurvivesParent` keeps a child whose parent is destroyed.
- `World.Clone` of an entity copies everything below it.
- `TransformSystem` brings all of it up to date, once per run, in a schedule or by hand.
- `TransformModule` registers the components.

```csharp
var runtime = new RuntimeBuilder().AddModule<TransformModule>().AddModule<GameModule>().Build();
var world = runtime.CreateWorld();
var schedule = world.Schedule()
  .Group("Simulation", group => group.Add<DriveTanks>())
  .Group("Transforms", group => group.Add<TransformSystem>())
  .Build();

world.Add(turret, LocalTransform.Identity with { Position = new Vector3(0, 2, 0) });
world.Add<WorldTransform>(turret);
world.Add(turret, new Parent { Value = tank });

schedule.Run(); // the turret has moved with its tank
```

The [guide to hierarchies](https://roxy.baliestri.dev/docs/hierarchies) has a complete program, and covers destroying,
cloning, cycles, snapshots, and drawing with an engine.

## License

Roxy DOTS is released under the [zlib/libpng License](https://github.com/baliestri/roxy-dots/blob/main/LICENSE.md).

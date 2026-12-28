# Stride

`Roxy.Entities.Stride` draws every entity of a crowd through one instanced model, without a Stride entity per item. It is
a separate package; `Roxy.Entities` itself depends on no engine.

## Requirements

| Stride | Project target framework |
| ------ | ------------------------ |
| 4.5    | `net10.0`                |

- The .NET SDK 10.0.405 or a later patch, because the source generator needs its compiler.
- Desktop. CI draws with Vulkan on Linux x64, under the JIT and as a NativeAOT executable. The sample below also ran with
  Vulkan on Windows. Direct3D and other platforms are untested.

Stride 4.5 is in beta, so the package is not on NuGet.org yet: a stable package cannot depend on a beta. Until then, build
it from this repository with `devenv tasks run roxy:pack` and `devenv tasks run stride:pack`, and add
`artifacts/packages` as a package source. Stride 4.4 is not supported, because it depends on an image library with known vulnerabilities.

The package brings `Roxy.Entities` with it, including the source generator and the analyzers.

## A crowd

Your own script owns the World, the schedule, and the renderer. Attach this one to an entity that has a model:

```csharp
using Roxy.Entities;
using Roxy.Entities.Stride;
using Stride.Core.Mathematics;
using Stride.Engine;

public class CrowdScript : SyncScript
{
  private World _world = null!;
  private Schedule _schedule = null!;
  private CrowdRenderer<Walker> _crowd = null!;

  public override void Start()
  {
    var runtime = new RuntimeBuilder().AddModule<StrideModule>().AddModule<GameModule>().Build();
    _world = runtime.CreateWorld();
    _schedule = _world.Schedule().Group("Simulation", group => group.Add<WalkSystem>()).Build();

    for (var index = 0; index < 10_000; index++)
    {
      var walker = _world.Create();
      var position = new Vector3(index % 100 * 2, 0, index / 100 * 2);
      _world.Add(walker, InstanceTransform.FromMatrix(Matrix.Translation(position)));
      _world.Add(walker, new Velocity { Z = 1 });
      _world.Add<Walker>(walker);
    }

    _crowd = new CrowdRenderer<Walker>(_world, (Game)Game, Entity.Get<ModelComponent>(), initialCapacity: 10_000);
  }

  public override void Update()
  {
    _world.SetResource(new DeltaTime { Seconds = (float)Game.UpdateTime.Elapsed.TotalSeconds });
    _schedule.Run();
    _crowd.Sync();
  }

  public override void Cancel()
  {
    _crowd.Dispose();
    _schedule.Dispose();
    _world.Dispose();
  }
}

[Module]
public partial struct GameModule;

[Tag]
public struct Walker : IComponent;

[Component]
public struct Velocity : IComponent
{
  public float Z;
}

public struct DeltaTime
{
  public float Seconds;
}

[System]
public readonly partial struct WalkSystem : ISystem
{
  public void Execute(ref InstanceTransform transform, in Velocity velocity, [Resource] in DeltaTime delta)
    => transform.OriginZ += velocity.Z * delta.Seconds;
}
```

Roxy and Stride both have a type named `Entity`. When a file has to name both, give one an alias:

```csharp
using SceneEntity = Stride.Engine.Entity;
```

## Transforms

`InstanceTransform` holds the first twelve floats of a Stride `Matrix`, in the order they have in memory. `BasisXY` is the
Y coordinate of the X axis. Convert with `InstanceTransform.FromMatrix` and `ToMatrix`, or write the fields directly in a
system. Transforms are in world space: the one of the entity that has the model has no effect. The default value has zero
scale and draws nothing visible.

## One tag, one crowd

A `CrowdRenderer<TTag>` draws the entities that have both `TTag` and `InstanceTransform`. Use one tag, one entity with a
model, and one renderer for each combination of model and materials. If the tag implements `IEnableableComponent`,
disabling it hides an entity without a structural change.

## Capacity

When the crowd does not fit, the capacity doubles; it never shrinks. Each instance takes 128 bytes on the CPU and as many on
the GPU, because Stride also needs the inverse of every transform. `Sync` uploads only the part in use, and allocates no
managed memory while the capacity is stable.

## Ownership and errors

- Create the renderer after the graphics compositor is set, and do not replace the compositor while a crowd exists. The
  renderer adds instancing and one upload step to it, which all crowds share and which stay there.
- The renderer controls `ModelComponent.Enabled`, because Stride draws an instanced model once when it has no instances.
- The constructor refuses a model without an entity, an entity that already has an `InstancingComponent`, and a
  compositor that cannot draw meshes.
- Call `Sync` on the main thread, after the schedule. It takes read access, so it fails while something else is writing.
  When reading the World fails, nothing is uploaded and the previous frame remains.
- Dispose the renderer before the World. Disposing hides the crowd and frees its buffers, and leaves the model to you.
- Register `StrideModule`, or preparing the renderer fails.

## Compared with one Stride entity per item

The [Stride Crowd sample](https://github.com/baliestri/roxy-dots-samples/tree/develop/examples/Stride.Crowd) moves the same
crowd in both cases and draws it through `CrowdRenderer`, or with one Stride entity per item. Median frame time:

| Entities | `CrowdRenderer` (ms) | One Stride entity per item (ms) |
| -------: | -------------------: | ------------------------------: |
|    1,000 |                 0.60 |                            2.24 |
|   10,000 |                 0.98 |                            9.77 |
|   50,000 |                 2.10 |                           51.08 |

One run of 600 frames per row, on an AMD Ryzen 5 5600G and an NVIDIA GeForce RTX 3060, on Windows at 1280x720, with
Stride 4.5.0, Vulkan, and .NET 10.0.16.

## Building on Linux

With an empty NuGet cache, the asset compiler of Stride may fail to download its own dependencies, because it rejects the
signatures of some old packages. Restore them with the .NET SDK first, as
[this project](../tests/Roxy.Entities.Stride.Smoke.Restore/Roxy.Entities.Stride.Smoke.Restore.csproj) does. It also needs
the Liberation Sans font.

## Not covered

2D, animation, colors and custom data per instance, physics, culling per entity, and synchronizing entities with Stride
entities. Stride culls the crowd as a whole, with a box around the origins plus the size of the model. That size ignores the
scale of the instances, so a crowd with very large scales can disappear too early at the edges of the screen.

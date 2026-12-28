# Godot

`Roxy.Entities.Godot` draws every entity of a crowd through one `MultiMesh`, without a Node per entity. It is a
separate package; `Roxy.Entities` itself depends on no engine.

## Requirements

| Godot      | Project target framework |
| ---------- | ------------------------ |
| 4.4 to 4.7 | `net8.0`                 |
| 4.8        | `net10.0`                |

- The .NET edition of Godot, with its official single-precision builds. Builds with `precision=double` are not
  supported.
- The .NET SDK 10.0.405 or a later patch, also for `net8.0` projects, because the source generator needs its compiler.
- Desktop. Mobile is untested, and Godot 4 cannot export C# projects to the web.

```shell
dotnet add package Roxy.Entities.Godot
```

The package brings `Roxy.Entities` with it, including the source generator and the analyzers.

## A crowd

Your own Node owns the World, the schedule, and the renderer. Attach this script to a `MultiMeshInstance3D`:

```csharp
using Godot;
using Roxy.Entities;
using Roxy.Entities.Godot;

public partial class CrowdNode : MultiMeshInstance3D
{
  private World _world = null!;
  private Schedule _schedule = null!;
  private CrowdRenderer<Walker> _crowd = null!;

  public override void _Ready()
  {
    var runtime = new RuntimeBuilder().AddModule<GodotModule>().AddModule<GameModule>().Build();
    _world = runtime.CreateWorld();
    _schedule = _world.Schedule().Group("Simulation", group => group.Add<WalkSystem>()).Build();

    for (var index = 0; index < 10_000; index++)
    {
      var entity = _world.Create();
      var position = new Vector3(index % 100 * 2, 0, index / 100 * 2);
      _world.Add(entity, InstanceTransform.FromTransform(new Transform3D(Basis.Identity, position)));
      _world.Add(entity, new Velocity { Z = 1 });
      _world.Add<Walker>(entity);
    }

    Multimesh = new MultiMesh
    {
      TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
      Mesh = new BoxMesh(),
      // Fixed bounds that cover the crowd save the engine from recalculating them on every upload.
      CustomAabb = new Aabb(new Vector3(-10, -10, -10), new Vector3(220, 20, 1_000)),
    };
    _crowd = new CrowdRenderer<Walker>(_world, Multimesh, initialCapacity: 10_000);
  }

  public override void _Process(double delta)
  {
    _world.SetResource(new DeltaTime { Seconds = (float)delta });
    _schedule.Run();
    _crowd.Sync();
  }

  public override void _ExitTree()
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

## Transforms

`InstanceTransform` holds the twelve floats of one instance in the order of Godot's 3D buffer, so whole chunks are
copied as blocks. `BasisXY` is the Y coordinate of the X axis. Convert with `InstanceTransform.FromTransform` and
`ToTransform`, or write the fields directly in a system. The default value has zero scale and draws nothing visible.

## One tag, one crowd

A `CrowdRenderer<TTag>` draws the entities that have both `TTag` and `InstanceTransform`. Use one tag, one `MultiMesh`,
and one renderer for each combination of mesh and materials. If the tag implements `IEnableableComponent`, disabling it
hides an entity without a structural change.

## Capacity

The renderer controls `InstanceCount`, `VisibleInstanceCount`, and the buffer of its `MultiMesh`. When the crowd does not
fit, the capacity doubles; it never shrinks. Godot requires a buffer of the full capacity, so every `Sync` uploads the
unused part too: choose an `initialCapacity` close to the size you expect. `Sync` allocates no managed memory while the
capacity is stable.

## Ownership and errors

- Dispose the renderer before the World. Disposing hides the crowd and frees the native buffer, and leaves the
  `MultiMesh` to you.
- Call `Sync` on the main thread, after the schedule. It takes read access, so it fails while something else is writing.
  When reading the World fails, nothing is uploaded and the previous frame remains.
- The constructor refuses a `MultiMesh` that is not 3D or that uses colors or custom data.
- Register `GodotModule`, or preparing the renderer fails.

## Compared with one Node per entity

The [Godot Crowd sample](https://github.com/baliestri/roxy-dots-samples/tree/develop/examples/Godot.Crowd) moves the same
crowd in both cases and draws it through `CrowdRenderer`, or with one `MeshInstance3D` per entity. Median frame time:

| Entities | `CrowdRenderer` (ms) | One Node per entity (ms) |
| -------: | -------------------: | -----------------------: |
|    1,000 |                 0.78 |                     1.02 |
|   10,000 |                 0.61 |                    10.12 |
|   50,000 |                 1.49 |                    61.82 |

One run of 600 frames per row, on an AMD Ryzen 5 5600G and an NVIDIA GeForce RTX 3060, on Windows at 1280x720, with
Godot 4.8, Forward+, and .NET 11.0.1.

These are measurements from one machine, not performance targets. Differences of a fraction of a millisecond are noise.
Both cases run the same Roxy simulation, so the table compares drawing, and not Roxy with game logic written in Nodes.
The sample has a benchmark mode to measure your own machine.

## Not covered

2D, colors and custom data per instance, physics interpolation, culling per entity, and synchronizing entities with Nodes.
Godot culls the `MultiMesh` as a whole.

# MonoGame and FNA

MonoGame and FNA have no scene nodes, so there is no cost per node to remove and no integration package. Reference
`Roxy.Entities` in the game and use it directly: a World holds the state, a schedule updates it, and a prepared query hands
it to a `SpriteBatch` in 2D, or to an instance buffer in 3D.

## Requirements

| Framework                                                          | Project target framework |
| ------------------------------------------------------------------ | ------------------------ |
| MonoGame 3.8.6                                                     | `net8.0` or `net10.0`    |
| FNA, through the [FNA.NET](https://github.com/FNA-NET/FNA) package | `net10.0`                |

- FNA has no official NuGet package. FNA.NET is a third-party fork, and in a `net8.0` project it does not find its native
  libraries. The official project, referenced from source, is untested.
- The .NET SDK 10.0.405 or a later patch, also for `net8.0` projects, because the source generator needs its compiler.

```shell
dotnet add package Roxy.Entities
```

XNA itself runs on .NET Framework, which `Roxy.Entities` does not support. FNA and MonoGame offer the same API on current
.NET.

## A crowd in 2D

The `Game` owns the World, the schedule, and the query. This is a complete `Program.cs`:

```csharp
using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Roxy.Entities;

using var game = new CrowdGame();
game.Run();

public sealed class CrowdGame : Game
{
  private World _world = null!;
  private Schedule _schedule = null!;
  private PreparedQuery _walkers = null!;
  private QueryColumn<Position> _positions;
  private SpriteBatch _batch = null!;
  private Texture2D _pixel = null!;

  public CrowdGame()
  {
    // The manager registers itself in the services of the game.
    _ = new GraphicsDeviceManager(this);
  }

  protected override void LoadContent()
  {
    _batch = new SpriteBatch(GraphicsDevice);
    _pixel = new Texture2D(GraphicsDevice, 1, 1);
    _pixel.SetData(new[] { Color.White });

    var runtime = new RuntimeBuilder().AddModule<GameModule>().Build();
    _world = runtime.CreateWorld();
    _schedule = _world.Schedule().Group("Simulation", group => group.Add<WalkSystem>()).Build();
    _walkers = _world.Query().All<Walker>().Read<Position>().Prepare();
    _positions = _walkers.Column<Position>();

    for (var index = 0; index < 10_000; index++)
    {
      var entity = _world.Create();
      _world.Add(entity, new Position { X = index % 100 * 8, Y = index / 100 * 4 });
      _world.Add(entity, new Velocity { X = 10 });
      _world.Add<Walker>(entity);
    }
  }

  protected override void Update(GameTime gameTime)
  {
    _world.SetResource(new DeltaTime { Seconds = (float)gameTime.ElapsedGameTime.TotalSeconds });
    _schedule.Run();
    base.Update(gameTime);
  }

  protected override void Draw(GameTime gameTime)
  {
    GraphicsDevice.Clear(Color.Black);
    _batch.Begin();
    using (var scope = _walkers.Read())
    {
      foreach (var chunk in scope)
      {
        foreach (ref readonly var position in chunk.Read(_positions))
        {
          _batch.Draw(_pixel, new Vector2(position.X, position.Y), null, Color.Orange, 0, Vector2.Zero, 3,
            SpriteEffects.None, 0);
        }
      }
    }

    _batch.End();
    base.Draw(gameTime);
  }

  protected override void UnloadContent()
  {
    _schedule.Dispose();
    _world.Dispose();
    _pixel.Dispose();
    _batch.Dispose();
  }
}

[Module]
public partial struct GameModule;

[Tag]
public struct Walker : IComponent;

[Component]
public struct Position : IComponent
{
  public float X;
  public float Y;
}

[Component]
public struct Velocity : IComponent
{
  public float X;
}

public struct DeltaTime
{
  public float Seconds;
}

[System]
public readonly partial struct WalkSystem : ISystem
{
  public void Execute(ref Position position, in Velocity velocity, [Resource] in DeltaTime delta)
    => position.X += velocity.X * delta.Seconds;
}
```

## A crowd in 3D

In 3D, a draw call per entity is what costs the most. Hardware instancing draws the whole crowd with one call: the GPU
repeats a mesh, and reads the place of each copy from a second vertex buffer. Keep that data in a component with exactly
the layout that the shader reads, and whole chunks can be copied to the buffer:

```csharp
[Component]
[StructLayout(LayoutKind.Sequential)]
public struct Pose : IComponent
{
  public float X;
  public float Z;
  public float Sin;
  public float Cos;
}
```

This class draws a query of poses, with any mesh that has positions and normals:

```csharp
using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Roxy.Entities;

public sealed class InstancedCrowd : IDisposable
{
  // One Vector4 per instance, which the shader receives as TEXCOORD1.
  private static readonly VertexDeclaration _declaration =
    new(new VertexElement(0, VertexElementFormat.Vector4, VertexElementUsage.TextureCoordinate, 1));

  private readonly GraphicsDevice _device;
  private readonly Effect _effect;
  private readonly VertexBuffer _vertices;
  private readonly IndexBuffer _indices;
  private readonly DynamicVertexBuffer _instances;
  private readonly VertexBufferBinding[] _bindings;
  private readonly PreparedQuery _query;
  private readonly QueryColumn<Pose> _column;
  private readonly Pose[] _poses;

  public InstancedCrowd(GraphicsDevice device, Effect effect, VertexBuffer vertices, IndexBuffer indices, World world, int capacity)
  {
    _device = device;
    _effect = effect;
    _vertices = vertices;
    _indices = indices;
    _instances = new DynamicVertexBuffer(device, _declaration, capacity, BufferUsage.WriteOnly);
    _bindings = new[] { new VertexBufferBinding(vertices), new VertexBufferBinding(_instances, 0, 1) };
    _query = world.Query().All<Walker>().Read<Pose>().Prepare();
    _column = _query.Column<Pose>();
    _poses = new Pose[capacity];
  }

  public void Draw(Matrix viewProjection)
  {
    var count = 0;
    using (var scope = _query.Read())
    {
      foreach (var chunk in scope)
      {
        var poses = chunk.Read(_column);
        poses.CopyTo(_poses.AsSpan(count));
        count += poses.Length;
      }
    }

    if (count == 0)
    {
      return;
    }

    _instances.SetData(_poses, 0, count, SetDataOptions.Discard);
    _device.DepthStencilState = DepthStencilState.Default;
    _device.BlendState = BlendState.Opaque;
    _device.SetVertexBuffers(_bindings);
    _device.Indices = _indices;
    _effect.Parameters["ViewProjection"].SetValue(viewProjection);
    _effect.CurrentTechnique.Passes[0].Apply();
    _device.DrawInstancedPrimitives(PrimitiveType.TriangleList, 0, 0, _vertices.VertexCount, 0, _indices.IndexCount / 3, count);
  }

  public void Dispose() => _instances.Dispose();
}
```

- The capacity is fixed: with more entities than that, the copy throws. Create a larger one when the crowd grows.
- `SpriteBatch` turns the depth buffer off, so the class sets the depth and blend states again on every draw.
- FNA only has this overload of `DrawInstancedPrimitives`. MonoGame marks it as obsolete, and offers one without the vertex
  arguments.

### The shader

`BasicEffect` cannot draw instances, so the crowd needs its own effect. The vertex shader receives the vertex of the mesh and
the pose of the instance together:

```hlsl
struct Input {
  float4 Position : POSITION0;
  float3 Normal : NORMAL0;
  float4 Pose : TEXCOORD1; // X, Z, Sin, Cos
};
```

The complete [`Crowd.fx`](https://github.com/baliestri/roxy-dots-samples/blob/develop/examples/Model.Crowd/Shared/Crowd.fx)
is in the sample. Each framework needs its own compiled form, and both compilers need Windows, or Wine:

```shell
mgfxc Crowd.fx Crowd.mgfx /Profile:OpenGL
fxc /T fx_2_0 /Fo Crowd.fxb Crowd.fx
```

`mgfxc` is a .NET tool, `dotnet-mgfxc`, and must have the same version as MonoGame. `fxc` comes with the Windows SDK. Load the
result with `new Effect(GraphicsDevice, bytes)`. Editors that check HLSL with DXC warn that the `technique` block is
deprecated; keep it, because both compilers here need it.

## Updating and drawing

- `Update` runs the schedule, and `Draw` only reads. With a fixed time step, the framework may call `Update` more than once
  before a `Draw`, so do not change the World while drawing.
- Prepare the query once and keep it. Reading it allocates no managed memory in a stable frame.
- Everything inside the read scope runs before it closes. Do not create or destroy entities there; record them in a
  [command buffer](Command-Buffers.md) instead.
- The order of the rows is [unspecified](Queries.md). When sprites overlap, pass a layer depth and a
  `SpriteSortMode`, or draw one query per layer.
- Keep textures and other objects of the framework out of components, which are unmanaged. Store an index into an array
  that the game owns.

## What to expect

In 2D, an ECS does not make `SpriteBatch` faster, and drawing takes most of the frame in a simple game. In our
[2D sample](https://github.com/baliestri/roxy-dots-samples/tree/develop/examples/Sprite.Crowd), a system on one thread moves
50,000 walkers in about the same time as a loop over one object per walker. The same system marked as
[parallel](Parallel-Systems.md) takes less than half of that.

In 3D, the gain comes from instancing, and the component layout keeps the copy to the GPU cheap. Median frame time of our
[3D sample](https://github.com/baliestri/roxy-dots-samples/tree/develop/examples/Model.Crowd) with 50,000 boxes, on Windows with
an NVIDIA GeForce RTX 3060:

| Framework | One instanced call | One call per entity |
| --------- | -----------------: | ------------------: |
| MonoGame  |            0.40 ms |            49.17 ms |
| FNA       |            0.74 ms |            79.52 ms |

These come from one run on one machine. The time with one call per entity varies between runs: a second one took 31.74 ms on
MonoGame and 70.92 ms on FNA. Both samples run on both frameworks and publish all their results.

## Not covered

Content, input, audio, loading and animating 3D models, and culling per entity. They work as in any other game of the
framework.

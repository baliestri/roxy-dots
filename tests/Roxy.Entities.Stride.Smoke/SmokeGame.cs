// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Stride.Core.Mathematics;
using Stride.Engine;
using Stride.Rendering;
using Stride.Rendering.Colors;
using Stride.Rendering.Compositing;
using Stride.Rendering.Lights;
using Stride.Rendering.Materials;
using Stride.Rendering.Materials.ComputeColors;
using Stride.Rendering.ProceduralModels;
using SceneEntity = Stride.Engine.Entity;

namespace Roxy.Entities.Stride.Smoke;

/// <summary>Draws a crowd with the real engine, and the same scene with one Stride entity per item.</summary>
public sealed class SmokeGame : Game {
  private const int CROWD_SIZE = 40;
  private const int FEWEST_DRAWN_PIXELS = 10_000;
  private const int MAX_ATTEMPTS = 120;
  private const int MEASURED_FRAMES = 32;

  // Rasterization is exact, but the inverse of a matrix may round the last bit of a shaded color.
  private const int COLOR_TOLERANCE = 2;

  private readonly static Color _background = new(20, 40, 160);
  private readonly static List<Entity> _spawned = [];

  private readonly ImageProbe _probe = new();

  public string? Failure { get; private set; } = "The smoke did not finish.";

  protected override void BeginRun() {
    base.BeginRun();
    Script.AddTask(async () =>
    {
      try {
        // Everything here must resume on the main thread, which runs the scripts.
        await Run().ConfigureAwait(true);
        Failure = null;
      }
      catch (Exception exception) {
        Failure = exception.ToString();
      }

      Exit();
    });
  }

  private async Task Run() {
    var runtime = new RuntimeBuilder().AddModule<StrideModule>().AddModule<SmokeModule>().Build();
    using var world = runtime.CreateWorld();
    var scene = SceneSystem.SceneInstance.RootScene;
    var model = CreateModel();
    var host = new SceneEntity { new ModelComponent(model) };
    var otherHost = new SceneEntity { new ModelComponent(model) };
    host.Scene = scene;
    otherHost.Scene = scene;

    CheckRefusals(world, scene, host);
    var crowd = Create<Crowd>(world, host, 2);
    var other = Create<OtherCrowd>(world, otherHost, 1);
    CheckSecondCrowd(world, host);
    Check(CountDrawn(await Capture().ConfigureAwait(true)) == 0, "a crowd that never synced draws nothing");
    crowd.Sync();
    other.Sync();
    Check(CountDrawn(await Capture().ConfigureAwait(true)) == 0, "an empty crowd draws nothing");

    Spawn(world);
    crowd.Sync();
    other.Sync();
    Check(crowd.VisibleCount == CROWD_SIZE && other.VisibleCount == 1, "every entity is visible");
    Check(crowd.Capacity == 64 && other.Capacity == 1, "the capacity doubles only where needed");
    var drawn = await CaptureDrawn().ConfigureAwait(true);

    await CheckAllocations(crowd, other).ConfigureAwait(true);
    AssertSame(drawn, await Capture().ConfigureAwait(true), "a synced crowd is stable");

    await CheckEmptying(world, crowd, other, drawn).ConfigureAwait(true);

    crowd.Dispose();
    crowd.Dispose();
    other.Dispose();
    Check(crowd.VisibleCount == 0 && host.Get<InstancingComponent>() is null, "disposing removes the instancing");
    Throws<ObjectDisposedException>(crowd.Sync, "Sync after Dispose fails");
    Check(CountDrawn(await Capture().ConfigureAwait(true)) == 0, "disposing hides the crowds");

    await CheckAgainstEntities(scene, model, drawn).ConfigureAwait(true);
  }

  private void CheckRefusals(World world, Scene scene, SceneEntity host) {
    var model = host.Get<ModelComponent>();
    SceneSystem.GraphicsCompositor = null;
    Throws<InvalidOperationException>(() => Create<Crowd>(world, host, 1), "a game without a compositor is refused");
    SceneSystem.GraphicsCompositor = new GraphicsCompositor { Game = new SceneRendererCollection() };
    Throws<InvalidOperationException>(() => Create<Crowd>(world, host, 1), "a compositor without meshes is refused");
    SetUpView(scene);
    Throws<ArgumentNullException>(() => _ = new CrowdRenderer<Crowd>(null!, this, model), "no World");
    Throws<ArgumentNullException>(() => _ = new CrowdRenderer<Crowd>(world, null!, model), "no game");
    Throws<ArgumentNullException>(() => _ = new CrowdRenderer<Crowd>(world, this, null!), "no model");
    Throws<ArgumentException>(() => _ = new CrowdRenderer<Crowd>(world, this, new ModelComponent()), "no entity");
    Throws<ArgumentOutOfRangeException>(() => Create<Crowd>(world, host, 0), "a capacity below one is refused");
    Check(host.Get<InstancingComponent>() is null, "a refused crowd leaves the entity alone");
  }

  private void CheckSecondCrowd(World world, SceneEntity host)
    => Throws<ArgumentException>(() => Create<Crowd>(world, host, 1), "an instanced entity is refused");

  private async Task CheckEmptying(World world, CrowdRenderer<Crowd> crowd, CrowdRenderer<OtherCrowd> other,
    Color[] drawn) {
    Clear(world);
    crowd.Sync();
    other.Sync();
    Check(crowd is { VisibleCount: 0, Capacity: 64 }, "an emptied crowd keeps its capacity");
    Check(CountDrawn(await Capture().ConfigureAwait(true)) == 0, "an emptied crowd draws nothing");
    Spawn(world);
    crowd.Sync();
    other.Sync();
    AssertSame(drawn, await Capture().ConfigureAwait(true), "a crowd comes back");
  }

  private async Task CheckAgainstEntities(Scene scene, Model model, Color[] drawn) {
    for (var index = 0; index <= CROWD_SIZE; index++) {
      var item = new SceneEntity { new ModelComponent(model) };
      item.Transform.UseTRS = false;
      item.Transform.LocalMatrix = Transform(index);
      item.Scene = scene;
    }

    AssertSame(await CaptureDrawn().ConfigureAwait(true), drawn, "a crowd looks like one entity per item");
  }

  private CrowdRenderer<TTag> Create<TTag>(World world, SceneEntity entity, int capacity)
    where TTag : unmanaged, IComponent
    => new(world, this, entity.Get<ModelComponent>(), capacity);

  private async Task CheckAllocations(CrowdRenderer<Crowd> crowd, CrowdRenderer<OtherCrowd> other) {
    // The crowds put their upload before the scene.
    var children = ((SceneRendererCollection)SceneSystem.GraphicsCompositor.Game).Children;
    var before = new AllocationProbe();
    var after = new AllocationProbe();
    children.Insert(1, after);
    children.Insert(0, before);

    // The runtime may allocate while it warms up. A cost per frame would be in every window.
    var fewestBytes = long.MaxValue;
    for (var window = 0; window < 4; window++) {
      var bytes = 0L;
      for (var frame = 0; frame < MEASURED_FRAMES; frame++) {
        var start = GC.GetAllocatedBytesForCurrentThread();
        crowd.Sync();
        other.Sync();
        bytes += GC.GetAllocatedBytesForCurrentThread() - start;
        await Script.NextFrame();
        bytes += after.AllocatedBytes - before.AllocatedBytes;
      }

      fewestBytes = Math.Min(fewestBytes, bytes);
    }

    children.Remove(before);
    children.Remove(after);
    Check(fewestBytes == 0, $"syncing and uploading at a stable capacity allocates nothing, not {fewestBytes} bytes");
  }

  private void SetUpView(Scene scene) {
    var camera = new CameraComponent { Slot = default };
    SceneSystem.GraphicsCompositor =
      GraphicsCompositorHelper.CreateDefault(false, camera: camera, clearColor: _background);
    var steps = new SceneRendererCollection();
    steps.Children.Add(SceneSystem.GraphicsCompositor.Game);
    steps.Children.Add(_probe);
    SceneSystem.GraphicsCompositor.Game = steps;
    var eye = new SceneEntity { camera };
    eye.Transform.Position = new Vector3(0, 14, 16);
    eye.Transform.Rotation = Quaternion.RotationX(MathUtil.DegreesToRadians(-42));
    eye.Scene = scene;

    // Without shadows and post effects, the image depends only on the transforms.
    var sun = new SceneEntity {
      new LightComponent { Type = new LightDirectional { Color = new ColorRgbProvider(Color.White) }, Intensity = 3 }
    };
    sun.Transform.Rotation = Quaternion.RotationX(MathUtil.DegreesToRadians(-60));
    sun.Scene = scene;
    var ambient = new SceneEntity {
      new LightComponent { Type = new LightAmbient { Color = new ColorRgbProvider(Color.White) }, Intensity = 0.2f }
    };
    ambient.Scene = scene;
  }

  private Model CreateModel() {
    var material = Material.New(GraphicsDevice, new MaterialDescriptor {
      Attributes = {
        Diffuse = new MaterialDiffuseMapFeature(new ComputeColor(Color.LightGreen)),
        DiffuseModel = new MaterialDiffuseLambertModelFeature()
      }
    });
    var model = new Model();
    new CubeProceduralModel { MaterialInstance = { Material = material } }.Generate(Services, model);
    return model;
  }

  private static Matrix Transform(int index) {
    var (row, column) = Math.DivRem(index, 7);
    return Matrix.Scaling(0.4f, 0.4f + index % 3 * 0.5f, 0.9f) *
           Matrix.RotationYawPitchRoll(index * 0.37f, index % 4 * 0.2f, index % 5 * 0.15f) *
           Matrix.Translation((column - 3) * 2, index % 2 * 0.5f, (row - 3) * 2);
  }

  private static void Spawn(World world) {
    for (var index = 0; index <= CROWD_SIZE; index++) {
      var entity = world.Create();
      world.Add(entity, InstanceTransform.FromMatrix(Transform(index)));
      if (index < CROWD_SIZE) {
        world.Add<Crowd>(entity);
      }
      else {
        world.Add<OtherCrowd>(entity);
      }

      _spawned.Add(entity);
    }
  }

  private static void Clear(World world) {
    foreach (var entity in _spawned) world.Destroy(entity);
    _spawned.Clear();
  }

  /// <summary>Lets the engine draw the current state once, and reads the image back.</summary>
  private async Task<Color[]> Capture() {
    _probe.Request();
    while (_probe.Image is null) await Script.NextFrame();
    return _probe.Image;
  }

  /// <summary>Waits for the shaders, which the engine compiles in the background, until the image is stable.</summary>
  private async Task<Color[]> CaptureDrawn() {
    var previous = await Capture().ConfigureAwait(true);
    for (var attempt = 0; attempt < MAX_ATTEMPTS; attempt++) {
      var current = await Capture().ConfigureAwait(true);
      if (CountDrawn(current) > FEWEST_DRAWN_PIXELS &&
          current.AsSpan().SequenceEqual(previous)) {
        return current;
      }

      previous = current;
    }

    throw new InvalidOperationException($"Failed: only {CountDrawn(previous)} pixels are drawn.");
  }

  private static int CountDrawn(Color[] image)
    => image.Count(pixel => pixel != image[0]);

  private static void AssertSame(Color[] expected, Color[] actual, string what) {
    var worst = 0;
    var different = 0;
    for (var index = 0; index < expected.Length; index++) {
      var (a, b) = (expected[index], actual[index]);
      var difference = Math.Max(Math.Abs(a.R - b.R), Math.Max(Math.Abs(a.G - b.G), Math.Abs(a.B - b.B)));
      worst = Math.Max(worst, difference);
      different += difference > 0 ? 1 : 0;
    }

    Console.WriteLine($"{what}: {different} pixels differ, by at most {worst}");
    Check(worst <= COLOR_TOLERANCE, what);
  }

  private static void Check(bool condition, string what) {
    if (!condition) {
      throw new InvalidOperationException($"Failed: {what}.");
    }
  }

  private static void Throws<TException>(Action action, string what) where TException : Exception {
    try {
      action();
    }
    catch (TException) {
      return;
    }

    throw new InvalidOperationException($"Failed: {what}.");
  }
}

// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.InteropServices;
using Godot;
using Roxy.Entities;
using Roxy.Entities.Godot;

/// <summary>Drives a crowd inside a headless engine and ends the process with the result.</summary>
public partial class Smoke : Node3D {
  private const int MEASURED_FRAMES = 32;

  private static bool IsHeadless => DisplayServer.GetName() == "headless";

  public override void _Ready() {
    try {
      Run();
      GD.Print($"Godot smoke passed on {Engine.GetVersionInfo()["string"]}, .NET {System.Environment.Version}.");
      GetTree().Quit();
    }
    catch (Exception exception) {
      GD.PrintErr($"Godot smoke failed: {exception}");
      GetTree().Quit(1);
    }
  }

  private void Run() {
    var runtime = new RuntimeBuilder().AddModule<GodotModule>().AddModule<SmokeModule>().Build();
    using var world = runtime.CreateWorld();
    using var multiMesh = new MultiMesh();
    multiMesh.TransformFormat = MultiMesh.TransformFormatEnum.Transform3D;
    multiMesh.Mesh = new BoxMesh();
    AddChild(new MultiMeshInstance3D { Multimesh = multiMesh });

    var renderer = new CrowdRenderer<Crowd>(world, multiMesh, 2);
    renderer.Sync();
    Check(renderer.VisibleCount == 0 && multiMesh.VisibleInstanceCount == 0, "an empty crowd shows nothing");

    var expected = new Transform3D(Basis.FromEuler(new Vector3(0.1f, 0.2f, 0.3f)).Scaled(new Vector3(1, 2, 3)),
      new Vector3(4, 5, 6));
    for (var index = 0; index < 5; index++) Spawn(world, expected.Translated(new Vector3(index, 0, 0)));
    renderer.Sync();

    Check(renderer.VisibleCount == 5 && multiMesh.VisibleInstanceCount == 5, "every entity is visible");
    Check(renderer.Capacity == 8 && multiMesh.InstanceCount == 8, "the capacity doubles");
    var buffer = RenderingServer.MultimeshGetBuffer(multiMesh.GetRid());
    Check(buffer.Length == 8 * 12, "the engine keeps the whole buffer");
    for (var index = 0; index < 5; index++) {
      var transform = expected.Translated(new Vector3(index, 0, 0));
      var stored = MemoryMarshal.Cast<float, InstanceTransform>(buffer.AsSpan())[index].ToTransform();
      Check(stored.IsEqualApprox(transform), $"the engine stores transform {index}");
      // The headless renderer keeps the buffer without interpreting it, so only a real one can confirm the layout.
      Check(IsHeadless || multiMesh.GetInstanceTransform(index).IsEqualApprox(transform),
        $"the engine reads transform {index} back");
    }

    // The runtime may allocate once on this thread while it warms up. A cost per frame would be in every window.
    var fewestBytes = long.MaxValue;
    for (var window = 0; window < 4; window++) {
      var before = GC.GetAllocatedBytesForCurrentThread();
      for (var frame = 0; frame < MEASURED_FRAMES; frame++) renderer.Sync();
      fewestBytes = Math.Min(fewestBytes, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    Check(fewestBytes == 0, "syncing at a stable capacity allocates nothing");

    renderer.Dispose();
    renderer.Dispose();
    Check(multiMesh.VisibleInstanceCount == 0, "disposing hides the crowd");
    Throws<ObjectDisposedException>(renderer.Sync, "Sync after Dispose fails");
    Throws<ArgumentOutOfRangeException>(() => _ = new CrowdRenderer<Crowd>(world, multiMesh, 0), "capacity below one");

    using var colored = new MultiMesh();
    colored.TransformFormat = MultiMesh.TransformFormatEnum.Transform3D;
    colored.UseColors = true;
    Throws<ArgumentException>(() => _ = new CrowdRenderer<Crowd>(world, colored), "colors are refused");

    using var flat = new MultiMesh();
    Throws<ArgumentException>(() => _ = new CrowdRenderer<Crowd>(world, flat), "2D is refused");
  }

  private static void Spawn(World world, Transform3D transform) {
    var entity = world.Create();
    world.Add(entity, InstanceTransform.FromTransform(transform));
    world.Add<Crowd>(entity);
  }

  private static void Check(bool condition, string expectation) {
    if (!condition) {
      throw new InvalidOperationException($"Expected: {expectation}.");
    }
  }

  private static void Throws<TException>(Action action, string expectation) where TException : Exception {
    try {
      action();
    }
    catch (TException) {
      return;
    }

    throw new InvalidOperationException($"Expected {typeof(TException).Name}: {expectation}.");
  }
}

[Module]
public partial struct SmokeModule;

[Tag]
public struct Crowd : IComponent;

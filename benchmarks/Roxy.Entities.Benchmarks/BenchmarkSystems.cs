// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using static Roxy.Entities.Benchmarks.BenchmarkComponents;

namespace Roxy.Entities.Benchmarks;

/// <summary>Systems whose runners are generated at build time.</summary>
[SuppressMessage("ReSharper", "MemberCanBePrivate.Global",
  Justification = "Execute is the kernel contract a consumer declares; it stays public as in the documented form.")]
internal static partial class BenchmarkSystems {
  /// <summary>The same per-row work as the array baseline and the handwritten query loops.</summary>
  [System]
  internal readonly partial struct MoveSystem : ISystem {
    public void Execute(ref Position position, in Velocity velocity)
      => position.Value += velocity.Value;
  }

  /// <summary>
  ///   The same work as <see cref="MoveSystem" /> with the chunks spread over the workers of the runtime. Without
  ///   workers it measures what the parallel runner costs when it runs on the calling thread alone.
  /// </summary>
  [System]
  [Parallel]
  internal readonly partial struct MoveParallelSystem : ISystem {
    public void Execute(ref Position position, in Velocity velocity)
      => position.Value += velocity.Value;
  }

  /// <summary>Four systems that each write a different component, so a concurrent group runs them together.</summary>
  [System]
  internal readonly partial struct NudgePositionSystem : ISystem {
    public void Execute(ref Position position)
      => position.Value += Vector3.UnitX;
  }

  [System]
  internal readonly partial struct NudgeVelocitySystem : ISystem {
    public void Execute(ref Velocity velocity)
      => velocity.Value += Vector3.UnitY;
  }

  [System]
  internal readonly partial struct NudgeDriveSystem : ISystem {
    public void Execute(ref Drive drive)
      => drive.Value += Vector3.UnitZ;
  }

  [System]
  internal readonly partial struct NudgeHealthSystem : ISystem {
    public void Execute(ref Health health)
      => health = new Health(health.Value + 1);
  }

  /// <summary>Records one command with a value for every row: what a system that only records costs.</summary>
  [System]
  internal readonly partial struct MarkSystem : ISystem {
    public void Execute(Entity entity, in Position position, CommandBuffer commands)
      => commands.Set(entity, in position);
  }

  /// <summary>
  ///   The same recording as <see cref="MarkSystem" /> with the chunks spread over the workers of the runtime.
  ///   Each thread records into a buffer of its own, and the commands are handed over in chunk order afterwards.
  /// </summary>
  [System]
  [Parallel]
  internal readonly partial struct MarkParallelSystem : ISystem {
    public void Execute(Entity entity, in Position position, CommandBuffer commands)
      => commands.Set(entity, in position);
  }

  /// <summary>
  ///   The same work as <see cref="MoveSystem" /> over a column that can be disabled, so its runner asks for every
  ///   row whether it is selected. With every row enabled the results are identical.
  /// </summary>
  [System]
  internal readonly partial struct MoveEnabledSystem : ISystem {
    public void Execute(ref Position position, in Drive drive)
      => position.Value += drive.Value;
  }

  /// <summary>
  ///   The same work as <see cref="MoveSystem" />, only over the chunks whose velocities were written since the
  ///   previous run. Nothing writes them between runs, so after the first run it visits no chunk.
  /// </summary>
  [System]
  [WithChanged<Velocity>]
  internal readonly partial struct MoveChangedSystem : ISystem {
    public void Execute(ref Position position, in Velocity velocity)
      => position.Value += velocity.Value;
  }

  internal struct Scale {
    public float Value;
  }

  /// <summary>
  ///   The same work scaled by a per-run input. With a scale of one the results are identical to
  ///   <see cref="MoveSystem" />; the extra multiplication makes this the baseline for the resource variant.
  /// </summary>
  [System]
  internal readonly partial struct MoveByInputSystem : ISystem {
    public void Execute(ref Position position, in Velocity velocity, [Input] in Scale scale)
      => position.Value += velocity.Value * scale.Value;
  }

  /// <summary>
  ///   The same kernel as <see cref="MoveByInputSystem" /> with the scale taken from a World resource, so the
  ///   difference between the two is the cost of looking the resource up once per run and reading through it.
  /// </summary>
  [System]
  internal readonly partial struct MoveByResourceSystem : ISystem {
    public void Execute(ref Position position, in Velocity velocity, [Resource] in Scale scale)
      => position.Value += velocity.Value * scale.Value;
  }
}

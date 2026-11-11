// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under zlib license.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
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

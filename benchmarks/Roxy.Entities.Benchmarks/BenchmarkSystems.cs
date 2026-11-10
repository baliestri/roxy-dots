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
}

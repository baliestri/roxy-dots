// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;

namespace Roxy.Entities.CodeAnalysis.Tests.Fixtures;

/// <summary>
///   Real systems that declare where they run in a group; their runners and their order declarations are
///   generated code. Each one appends its digit to a resource once per entity with Health, so the digits read in
///   the order the systems ran.
/// </summary>
[SuppressMessage("ReSharper", "MemberCanBePrivate.Global",
  Justification = "Execute is the kernel contract a consumer declares; it stays public as in the documented form.")]
internal static partial class OrderedSystems {
  [StructLayout(LayoutKind.Sequential)]
  internal struct Trace {
    public long Digits;
  }

  /// <summary>Declares nothing; the others place themselves around it.</summary>
  [System]
  [WithAll<Health>]
  internal readonly partial struct StepOneSystem : ISystem {
    public void Execute([Resource] ref Trace trace)
      => trace.Digits = trace.Digits * 10 + 1;
  }

  [System]
  [WithAll<Health>]
  [RunAfter<StepOneSystem>]
  internal readonly partial struct StepTwoSystem : ISystem {
    public void Execute([Resource] ref Trace trace)
      => trace.Digits = trace.Digits * 10 + 2;
  }

  /// <summary>Two constraints at once: after the second step and before the last one.</summary>
  [System]
  [WithAll<Health>]
  [RunAfter<StepTwoSystem>]
  [RunBefore<StepFourSystem>]
  internal readonly partial struct StepThreeSystem : ISystem {
    public void Execute([Resource] ref Trace trace)
      => trace.Digits = trace.Digits * 10 + 3;
  }

  /// <summary>Declares nothing, and is placed by the third step.</summary>
  [System]
  [WithAll<Health>]
  internal readonly partial struct StepFourSystem : ISystem {
    public void Execute([Resource] ref Trace trace)
      => trace.Digits = trace.Digits * 10 + 4;
  }

  /// <summary>Runs after <see cref="PongSystem" />, which runs after this one.</summary>
  [System]
  [WithAll<Health>]
  [RunAfter<PongSystem>]
  internal readonly partial struct PingSystem : ISystem {
    public void Execute([Resource] ref Trace trace)
      => trace.Digits++;
  }

  [System]
  [WithAll<Health>]
  [RunAfter<PingSystem>]
  internal readonly partial struct PongSystem : ISystem {
    public void Execute([Resource] ref Trace trace)
      => trace.Digits++;
  }
}

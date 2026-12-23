// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;

namespace Roxy.Entities.CodeAnalysis.Tests.Fixtures;

/// <summary>Declarations that are record structs, positional or not.</summary>
[SuppressMessage("ReSharper", "MemberCanBePrivate.Global",
  Justification = "Execute is the kernel contract a consumer declares; it stays public as in the documented form.")]
public static partial class RecordSystems {
  [Component]
  public record struct Charge(float Value) : IComponent;

  [Tag]
  public record struct Charging : IComponent;

  [System]
  [WithAll<Charging>]
  public readonly partial record struct ChargeSystem(float Amount) : ISystem {
    public void Execute(ref Charge charge)
      => charge.Value += Amount;
  }

  [System]
  [Parallel]
  [WithAll<Charging>]
  public readonly partial record struct ParallelChargeSystem(float Amount) : ISystem {
    public void Execute(ref Charge charge)
      => charge.Value += Amount;
  }
}

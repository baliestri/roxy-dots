// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;

namespace Roxy.Entities.CodeAnalysis.Tests.Fixtures;

/// <summary>
///   Real systems over components that can be disabled; their runners are generated code. Each one counts in
///   Health how often it ran for an entity.
/// </summary>
[SuppressMessage("ReSharper", "MemberCanBePrivate.Global",
  Justification = "Execute is the kernel contract a consumer declares; it stays public as in the documented form.")]
internal static partial class EnableableSystems {
  /// <summary>A column of a type that can be disabled.</summary>
  [System]
  internal readonly partial struct TickSystem : ISystem {
    public void Execute(ref Stunned stunned, ref Health health) {
      stunned.Seconds++;
      health.Value++;
    }
  }

  /// <summary>Requires a tag that can be disabled.</summary>
  [System]
  [WithAll<Visible>]
  internal readonly partial struct ShownSystem : ISystem {
    public void Execute(ref Health health)
      => health.Value++;
  }

  /// <summary>Excludes a component that can be disabled.</summary>
  [System]
  [WithNone<Stunned>]
  internal readonly partial struct FreeSystem : ISystem {
    public void Execute(ref Health health)
      => health.Value++;
  }

  /// <summary>Wants at least one of two types that can be disabled.</summary>
  [System]
  [WithAny<Stunned>]
  [WithAny<Visible>]
  internal readonly partial struct EitherSystem : ISystem {
    public void Execute(ref Health health)
      => health.Value++;
  }

  /// <summary>Takes a component that can be disabled as an optional one: ten when it has a value, one otherwise.</summary>
  [System]
  internal readonly partial struct PeekSystem : ISystem {
    public void Execute(ref Health health, OptionalRead<Stunned> stunned)
      => health.Value += stunned.HasValue ? 10 : 1;
  }

  /// <summary>Disables a component of every entity that has it enabled, through the command buffer.</summary>
  [System]
  [WithAll<Stunned>]
  internal readonly partial struct RecoverSystem : ISystem {
    public void Execute(Entity entity, CommandBuffer commands)
      => commands.SetEnabled<Stunned>(entity, false);
  }

  /// <summary>Waits for a tag that can be disabled to be enabled or disabled.</summary>
  [System]
  [WithChanged<Visible>]
  internal readonly partial struct BlinkSystem : ISystem {
    public void Execute(ref Health health)
      => health.Value++;
  }
}

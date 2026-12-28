// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;

namespace Roxy.Entities.CodeAnalysis.Tests.Fixtures;

/// <summary>Real systems that create and release something outside the World; their runners are generated code.</summary>
[SuppressMessage("ReSharper", "MemberCanBePrivate.Global",
  Justification = "Execute is the kernel contract a consumer declares; it stays public as in the documented form.")]
internal static partial class CleanupSystems {
  /// <summary>What keeps an entity until its body is released.</summary>
  [Component]
  internal readonly record struct Body(int Handle) : ICleanupComponent;

  /// <summary>Gives a body to every living entity with a position.</summary>
  [System]
  [WithAll<Position>]
  [WithNone<Body>]
  internal readonly partial struct CreateBodies(Physics physics) : ISystem {
    public void Execute(Entity entity, CommandBuffer commands)
      => commands.Add(entity, new Body(physics.Create()));
  }

  /// <summary>Releases the body of every entity that was destroyed.</summary>
  [System]
  [WithAll<AwaitingCleanup>]
  internal readonly partial struct ReleaseBodies(Physics physics) : ISystem {
    public void Execute(Entity entity, in Body body, CommandBuffer commands) {
      physics.Release(body.Handle);
      commands.Remove<Body>(entity);
    }
  }

  /// <summary>Releases the body of every entity that lost its position, whether it was destroyed or not.</summary>
  [System]
  [WithNone<Position>]
  internal readonly partial struct ReleaseOrphans(Physics physics) : ISystem {
    public void Execute(Entity entity, in Body body, CommandBuffer commands) {
      physics.Release(body.Handle);
      commands.Remove<Body>(entity);
    }
  }

  /// <summary>Marks the bodies of the entities that were destroyed.</summary>
  [System]
  [Parallel]
  [WithAll<AwaitingCleanup>]
  internal readonly partial struct MarkParallel : ISystem {
    public void Execute(ref Body body)
      => body = new Body(-body.Handle);
  }

  /// <summary>Counts the entities it runs for, which are all the living ones, twice when they have no position.</summary>
  [System]
  internal readonly partial struct CountSystem : ISystem {
    public void Execute(OptionalRead<Position> position, [Resource] ref ResourceSystems.Tally tally)
      => tally.Rows += position.HasValue ? 1 : 2;
  }

  /// <summary>Stands for an engine that hands out handles and has to be given each one back.</summary>
  internal sealed class Physics {
    private readonly HashSet<int> _bodies = [];
    private int _last;

    internal int Count => _bodies.Count;

    internal int Create() {
      _bodies.Add(++_last);
      return _last;
    }

    internal void Release(int handle) {
      if (!_bodies.Remove(handle)) {
        throw new InvalidOperationException($"Body {handle} does not exist.");
      }
    }
  }
}

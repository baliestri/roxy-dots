// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;

namespace Roxy.Entities.CodeAnalysis.Tests.Fixtures;

/// <summary>Real systems that take buffers and lookups of buffers; their runners are generated code.</summary>
[SuppressMessage("ReSharper", "MemberCanBePrivate.Global",
  Justification = "Execute is the kernel contract a consumer declares; it stays public as in the documented form.")]
internal static partial class BufferSystems {
  // Leaves a buffer of as many elements as the health says, whatever it had.
  private static void Refill(in Health health, WriteBuffer<Waypoint> path) {
    path.Clear();
    for (var index = 0; index < health.Value; index++) path.Add(new Waypoint(index));
  }

  private static void Gather(ReadBuffer<Follower> followers, ref Health total, ReadBufferLookup<Waypoint> paths) {
    foreach (var follower in followers.AsReadOnlySpan())
      if (paths.TryFind(follower.Target, out var path)) {
        total.Value += path.Length;
      }
  }

  [System]
  internal readonly partial struct RefillSystem : ISystem {
    public void Execute(in Health health, WriteBuffer<Waypoint> path)
      => Refill(in health, path);
  }

  [System]
  [Parallel]
  internal readonly partial struct RefillParallelSystem : ISystem {
    public void Execute(in Health health, WriteBuffer<Waypoint> path)
      => Refill(in health, path);
  }

  /// <summary>Adds the number of waypoints of every follower, each found through a lookup.</summary>
  [System]
  internal readonly partial struct GatherSystem : ISystem {
    public void Execute(ReadBuffer<Follower> followers, ref Health total, ReadBufferLookup<Waypoint> paths)
      => Gather(followers, ref total, paths);
  }

  [System]
  [Parallel]
  internal readonly partial struct GatherParallelSystem : ISystem {
    public void Execute(ReadBuffer<Follower> followers, ref Health total, ReadBufferLookup<Waypoint> paths)
      => Gather(followers, ref total, paths);
  }

  /// <summary>Gives every follower a waypoint with the health of the row.</summary>
  [System]
  internal readonly partial struct SendSystem : ISystem {
    public void Execute(in Health health, ReadBuffer<Follower> followers, WriteBufferLookup<Waypoint> paths) {
      foreach (var follower in followers.AsReadOnlySpan())
        if (paths.TryFind(follower.Target, out var path)) {
          path.Add(new Waypoint(health.Value));
        }
    }
  }

  /// <summary>Counts the entities whose waypoints were written since it last ran.</summary>
  [System]
  [WithChanged<Waypoint>]
  internal readonly partial struct WatchSystem : ISystem {
    public void Execute([Resource] ref ResourceSystems.Tally tally)
      => tally.Rows++;
  }

  /// <summary>Empties the buffers of the entities that are visible, and gives their memory back.</summary>
  [System]
  [WithAll<Visible>]
  internal readonly partial struct DropSystem : ISystem {
    public void Execute(WriteBuffer<Waypoint> path) {
      path.Clear();
      path.TrimExcess();
    }
  }
}

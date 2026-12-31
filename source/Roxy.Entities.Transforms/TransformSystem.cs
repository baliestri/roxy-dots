// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.Transforms;

/// <summary>
///   Brings hierarchies and world transforms up to date, at any depth. It destroys the children of destroyed parents,
///   detaches the ones with <see cref="SurvivesParent" />, makes <see cref="Child" /> agree with <see cref="Parent" />,
///   and computes the <see cref="WorldTransform" /> of what moved. In a schedule, it goes alone in a group after the
///   groups that change parents and transforms. By hand, prepare a <see cref="Runner" />.
/// </summary>
public readonly struct TransformSystem : ISchedulable<TransformSystem> {
  /// <summary>Prepares a runner bound to <paramref name="world" />. The runner does not own the World.</summary>
  public static Runner Prepare(World world)
    => new(world);

  // DeclareAccess keeps its default, unknown access. The schedule then runs this system by itself, without holding any
  // access, and it can change the structure of the World.
  static IScheduledSystem ISchedulable<TransformSystem>.Schedule(World world, in TransformSystem system)
    => new Scheduled(new Runner(world));

  private sealed class Scheduled(Runner runner) : IScheduledSystem {
    public void Run(CommandBuffer commands)
      => runner.Run();
  }

  /// <summary>Runs the system on one World. It remembers what it saw, so a World needs only one.</summary>
  public sealed class Runner {
    private readonly HierarchyUpdate _hierarchy;
    private readonly WorldTransformUpdate _transforms;
    private bool _isUnfinished;

    internal Runner(World world) {
      ArgumentNullException.ThrowIfNull(world);
      _hierarchy = new HierarchyUpdate(world);
      _transforms = new WorldTransformUpdate(world);
    }

    /// <summary>
    ///   Runs once. Requires no active access on the World, whose structure it changes. The first run looks at every
    ///   entity, the next ones at what changed. Fails before changing anything with a
    ///   <see cref="HierarchyCycleException" /> when an entity is its own ancestor, and with an
    ///   <see cref="InvalidOperationException" /> when a parent belongs to another World.
    /// </summary>
    public void Run() {
      // After a run that failed, the change filters no longer deliver what it saw.
      var all = _isUnfinished;
      _isUnfinished = true;
      _hierarchy.Run(all);
      _transforms.Run(all);
      _isUnfinished = false;
    }
  }
}

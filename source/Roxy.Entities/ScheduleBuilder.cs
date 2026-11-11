// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under zlib license.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities;

/// <summary>
///   Collects the groups of a schedule, in the order they will run. The order is exactly the one written here;
///   nothing is sorted or inferred.
/// </summary>
public sealed class ScheduleBuilder {
  private readonly List<(string Name, List<Func<World, IScheduledSystem>> Factories)> _groups = [];
  private readonly HashSet<string> _names = new(StringComparer.Ordinal);
  private readonly World _world;

  internal ScheduleBuilder(World world)
    => _world = world;

  /// <summary>
  ///   Adds a group. Its commands are played back when its last system finishes, before the next group runs.
  ///   Names are compared ordinally and must be unique and not empty.
  /// </summary>
  public ScheduleBuilder Group(string name, Action<ScheduleGroupBuilder> configure) {
    ArgumentException.ThrowIfNullOrEmpty(name);
    ArgumentNullException.ThrowIfNull(configure);
    if (_names.Contains(name)) {
      throw new ArgumentException($"The schedule already has a group named '{name}'.", nameof(name));
    }

    var group = new ScheduleGroupBuilder();
    configure(group);
    // Published only after the configuration ran, so a failing one leaves the builder unchanged.
    _names.Add(name);
    _groups.Add((name, group.Factories));
    return this;
  }

  /// <summary>
  ///   Prepares every system for the World and creates the schedule. It fails like preparing a system does, and
  ///   then nothing is created.
  /// </summary>
  public Schedule Build()
    => Schedule.Create(_world, _groups);
}

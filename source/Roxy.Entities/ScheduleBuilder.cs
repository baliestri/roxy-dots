// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Scheduling;

namespace Roxy.Entities;

/// <summary>
///   Collects the groups of a schedule. Groups run in the order written here. Inside a group, systems run in the
///   order they were added, except where a system declares that it runs before or after another one.
/// </summary>
public sealed class ScheduleBuilder {
  private readonly List<(string Name, List<ScheduleEntry> Entries)> _groups = [];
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
    _groups.Add((name, group.Entries));
    return this;
  }

  /// <summary>
  ///   Orders the systems of every group, prepares them for the World and creates the schedule. It fails like
  ///   preparing a system does, and then nothing is created.
  /// </summary>
  public Schedule Build()
    => Schedule.Create(_world, ScheduleSorter.Sort(_groups));
}

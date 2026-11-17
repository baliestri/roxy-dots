// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Dispatch;
using Roxy.Entities.Scheduling;

namespace Roxy.Entities;

/// <summary>
///   Runs the systems of a World in ordered groups, when the application asks. Each group has a command buffer
///   that its systems record into and that is played back when the group ends. The schedule does not own the
///   World and knows nothing about frames or time.
/// </summary>
public sealed class Schedule : IDisposable {
  private readonly Group[] _groups;
  private readonly Dictionary<string, int> _index;
  private readonly World _world;
  private bool _disposed;

  private Schedule(World world, Group[] groups) {
    _world = world;
    _groups = groups;
    _index = new Dictionary<string, int>(groups.Length, StringComparer.Ordinal);
    for (var index = 0; index < groups.Length; index++) _index.Add(groups[index].Name, index);
  }

  /// <summary>Releases the command buffers of the groups. Idempotent and valid after the World was disposed.</summary>
  public void Dispose() {
    if (_disposed) {
      return;
    }

    _disposed = true;
    foreach (var group in _groups) group.Commands.Dispose();
  }

  /// <summary>
  ///   Runs every group in order. Requires no active access on the World. An exception from a system or a failed
  ///   playback stops the run; nothing is rolled back and the schedule stays usable.
  /// </summary>
  public void Run() {
    ObjectDisposedException.ThrowIf(_disposed, this);
    foreach (var group in _groups) Run(group);
  }

  /// <summary>Runs one group, with the same rules as <see cref="Run()" />.</summary>
  public void Run(string group) {
    ArgumentNullException.ThrowIfNull(group);
    ObjectDisposedException.ThrowIf(_disposed, this);
    if (!_index.TryGetValue(group, out var index)) {
      throw new ArgumentException($"The schedule has no group named '{group}'.", nameof(group));
    }

    Run(_groups[index]);
  }

  /// <summary>Prepares the systems of every group, which are already in the order and batches they will run in.</summary>
  internal static Schedule Create(World world, List<ScheduleGroupPlan> plans) {
    var groups = new Group[plans.Count];
    var created = 0;
    try {
      foreach (var plan in plans) {
        var systems = new IScheduledSystem[plan.Entries.Count];
        for (var index = 0; index < systems.Length; index++)
          systems[index] = plan.Entries[index].Factory(world) ??
                           throw new InvalidOperationException("A system was scheduled as null.");

        groups[created] = new Group(plan.Name, systems, plan.Batches, world.CreateCommandBuffer());
        created++;
      }

      return new Schedule(world, groups);
    }
    catch {
      // The buffers created so far have no schedule to dispose them.
      for (var index = 0; index < created; index++) groups[index].Commands.Dispose();
      throw;
    }
  }

  private void Run(Group group) {
    // Checked for every group, so the rule does not depend on what its systems happen to need.
    _world.EnsureNoActiveAccess();
    var commands = group.Commands;
    // Also clears what a failed playback of the previous run left behind.
    commands.Reset();
    try {
      RunBatches(group, commands);
    }
    catch {
      // What the group recorded so far is discarded; the exception is the only trace of it.
      commands.Reset();
      throw;
    }

    if (commands.GetStatistics().Count == 0) {
      return;
    }

    var result = commands.Playback();
    commands.Reset();
    if (!result.Succeeded) {
      throw new SchedulePlaybackException(group.Name, result);
    }
  }

  // A batch of one runs as every system of a group always ran, straight into the buffer of the group.
  private void RunBatches(Group group, CommandBuffer commands) {
    var start = 0;
    foreach (var size in group.Batches) {
      if (size == 1) {
        group.Systems[start].Run(commands);
      }
      else {
        group.Dispatch!.Run(_world, group.Systems, start, size, commands);
      }

      start += size;
    }
  }

  private sealed class Group(string name, IScheduledSystem[] systems, int[] batches, CommandBuffer commands) {
    internal string Name { get; } = name;

    internal IScheduledSystem[] Systems { get; } = systems;

    internal int[] Batches { get; } = batches;

    internal CommandBuffer Commands { get; } = commands;

    /// <summary>Present only when a batch of the group has more than one system.</summary>
    internal BatchDispatch? Dispatch { get; } = batches.Any(static size => size > 1) ? new BatchDispatch() : null;
  }
}

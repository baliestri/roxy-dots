// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.Scheduling;

/// <summary>
///   Puts the systems of each group in the order their types declare. It runs once, when a schedule is built, and
///   before any system is prepared, so a schedule whose order cannot be satisfied prepares nothing.
/// </summary>
internal static class ScheduleSorter {
  /// <summary>
  ///   Sorts every group. <paramref name="declared" /> receives the order each system type declared, which batching
  ///   uses too, so a type is asked once per build.
  /// </summary>
  internal static List<(string Name, List<ScheduleEntry> Entries)> Sort(
    IReadOnlyList<(string Name, List<ScheduleEntry> Entries)> groups, out Dictionary<Type, ScheduleOrder> declared) {
    declared = Declare(groups);
    RejectSelfConstraints(groups, declared);
    RejectContradictedGroups(groups, declared);
    var sorted = new List<(string Name, List<ScheduleEntry> Entries)>(groups.Count);
    foreach (var (name, entries) in groups) sorted.Add((name, SortGroup(name, entries, declared)));
    return sorted;
  }

  // The order belongs to the type, so it is asked once however often and wherever the type was added.
  private static Dictionary<Type, ScheduleOrder> Declare(
    IReadOnlyList<(string Name, List<ScheduleEntry> Entries)> groups) {
    var declared = new Dictionary<Type, ScheduleOrder>();
    foreach (var (_, entries) in groups) {
      foreach (var entry in entries) {
        if (declared.ContainsKey(entry.System)) {
          continue;
        }

        var order = new ScheduleOrder();
        entry.DeclareOrder(order);
        declared.Add(entry.System, order);
      }
    }

    return declared;
  }

  private static void RejectSelfConstraints(IReadOnlyList<(string Name, List<ScheduleEntry> Entries)> groups,
    Dictionary<Type, ScheduleOrder> declared) {
    foreach (var (name, entries) in groups) {
      foreach (var entry in entries) {
        var order = declared[entry.System];
        if (order.Successors.Contains(entry.System) ||
            order.Predecessors.Contains(entry.System)) {
          throw ScheduleOrderException.Self(name, entry.System);
        }
      }
    }
  }

  // Groups run in the order they were written. A system that wants to run before one of an earlier group, or
  // after one of a later group, declares something no ordering inside its own group can deliver.
  private static void RejectContradictedGroups(IReadOnlyList<(string Name, List<ScheduleEntry> Entries)> groups,
    Dictionary<Type, ScheduleOrder> declared) {
    var first = new Dictionary<Type, int>();
    var last = new Dictionary<Type, int>();
    for (var group = 0; group < groups.Count; group++)
      foreach (var entry in groups[group].Entries) {
        first.TryAdd(entry.System, group);
        last[entry.System] = group;
      }

    for (var group = 0; group < groups.Count; group++)
      foreach (var entry in groups[group].Entries) {
        var order = declared[entry.System];
        foreach (var successor in order.Successors)
          if (first.TryGetValue(successor, out var earlier) &&
              earlier < group) {
            throw ScheduleOrderException.AcrossGroups(groups[group].Name, entry.System, true, groups[earlier].Name,
              successor);
          }

        foreach (var predecessor in order.Predecessors)
          if (last.TryGetValue(predecessor, out var later) &&
              later > group) {
            throw ScheduleOrderException.AcrossGroups(groups[group].Name, entry.System, false, groups[later].Name,
              predecessor);
          }
      }
  }

  private static List<ScheduleEntry> SortGroup(string name, List<ScheduleEntry> entries,
    Dictionary<Type, ScheduleOrder> declared) {
    var count = entries.Count;
    var positions = new Dictionary<Type, List<int>>();
    for (var index = 0; index < count; index++) {
      if (!positions.TryGetValue(entries[index].System, out var list)) {
        positions.Add(entries[index].System, list = []);
      }

      list.Add(index);
    }

    // An edge from a to b means a runs before b. A type that is not in this group has no positions, so a
    // constraint that names it adds nothing.
    var edges = new HashSet<(int From, int To)>();
    for (var index = 0; index < count; index++) {
      var order = declared[entries[index].System];
      foreach (var successor in order.Successors)
        if (positions.TryGetValue(successor, out var targets)) {
          foreach (var target in targets) edges.Add((index, target));
        }

      foreach (var predecessor in order.Predecessors)
        if (positions.TryGetValue(predecessor, out var sources)) {
          foreach (var source in sources) edges.Add((source, index));
        }
    }

    return edges.Count == 0 ? entries : Emit(name, entries, edges);
  }

  // A stable topological order: each step emits the ready system that was added first, so systems that no
  // constraint relates stay in the order of Add.
  private static List<ScheduleEntry> Emit(string name, List<ScheduleEntry> entries,
    HashSet<(int From, int To)> edges) {
    var count = entries.Count;
    var pending = new int[count];
    foreach (var (_, to) in edges) pending[to]++;
    var emitted = new bool[count];
    var sorted = new List<ScheduleEntry>(count);
    while (sorted.Count < count) {
      var next = -1;
      for (var index = 0; index < count && next < 0; index++)
        if (!emitted[index] &&
            pending[index] == 0) {
          next = index;
        }

      if (next < 0) {
        throw ScheduleOrderException.Cycle(name, FindCycle(entries, edges, emitted));
      }

      emitted[next] = true;
      sorted.Add(entries[next]);
      foreach (var (from, to) in edges)
        if (from == next) {
          pending[to]--;
        }
    }

    return sorted;
  }

  // Every system that could not be emitted waits for another one that could not either, so walking from one to
  // the first it waits for must come back to a system already visited. That closed part of the walk is a cycle;
  // systems that only wait for the cycle are left out. The result starts at the system of the cycle that was
  // added first, and each system of it runs before the next.
  private static Type[] FindCycle(List<ScheduleEntry> entries, HashSet<(int From, int To)> edges, bool[] emitted) {
    var walk = new List<int>();
    var current = Array.IndexOf(emitted, false);
    while (!walk.Contains(current)) {
      walk.Add(current);
      var waitsFor = -1;
      foreach (var (from, to) in edges)
        if (to == current &&
            !emitted[from] &&
            (waitsFor < 0 || from < waitsFor)) {
          waitsFor = from;
        }

      current = waitsFor;
    }

    // The walk went against the direction of execution, so the cycle is read backwards.
    var cycle = walk.GetRange(walk.IndexOf(current), walk.Count - walk.IndexOf(current));
    cycle.Reverse();
    var start = cycle.IndexOf(cycle.Min());
    var path = new Type[cycle.Count + 1];
    for (var index = 0; index <= cycle.Count; index++)
      path[index] = entries[cycle[(start + index) % cycle.Count]].System;

    return path;
  }
}

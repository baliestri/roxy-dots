// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under zlib license.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.Scheduling;

/// <summary>
///   Puts the systems of each group in the order their types declare. It runs once, when a schedule is built, and
///   before any system is prepared.
/// </summary>
internal static class ScheduleSorter {
  internal static List<(string Name, List<ScheduleEntry> Entries)> Sort(
    IReadOnlyList<(string Name, List<ScheduleEntry> Entries)> groups) {
    var declared = Declare(groups);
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
        throw new InvalidOperationException($"The systems of group '{name}' cannot be ordered.");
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
}

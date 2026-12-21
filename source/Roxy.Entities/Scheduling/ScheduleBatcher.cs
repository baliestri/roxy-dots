// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.Scheduling;

/// <summary>
///   Cuts a sorted group into consecutive batches of systems that may run at the same time. It runs once, when a
///   schedule is built.
/// </summary>
internal static class ScheduleBatcher {
  /// <summary>
  ///   Walking the group in order, a system joins the current batch when it conflicts with none of its systems
  ///   and no order is declared between it and any of them, in either direction; otherwise it starts a new one.
  /// </summary>
  internal static int[] Batch(List<ScheduleEntry> entries, IReadOnlyDictionary<Type, ScheduleOrder> orders,
    IReadOnlyDictionary<Type, ScheduleAccess> access) {
    var sizes = new List<int>();
    var start = 0;
    for (var index = 0; index < entries.Count; index++)
      if (index > start &&
          !Joins(entries, start, index, orders, access)) {
        sizes.Add(index - start);
        start = index;
      }

    if (entries.Count > start) {
      sizes.Add(entries.Count - start);
    }

    return [.. sizes];
  }

  /// <summary>A batch of one per system: how a group that does not run concurrently runs.</summary>
  internal static int[] Single(int count) {
    var sizes = new int[count];
    Array.Fill(sizes, 1);
    return sizes;
  }

  private static bool Joins(List<ScheduleEntry> entries, int start, int candidate,
    IReadOnlyDictionary<Type, ScheduleOrder> orders, IReadOnlyDictionary<Type, ScheduleAccess> access) {
    var type = entries[candidate].System;
    for (var member = start; member < candidate; member++) {
      var other = entries[member].System;
      if (access[type].ConflictsWith(access[other]) ||
          Ordered(orders[type], other) ||
          Ordered(orders[other], type)) {
        return false;
      }
    }

    return true;
  }

  private static bool Ordered(ScheduleOrder order, Type other)
    => order.Successors.Contains(other) || order.Predecessors.Contains(other);
}

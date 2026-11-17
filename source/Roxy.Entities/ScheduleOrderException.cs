// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities;

/// <summary>
///   Thrown when a <see cref="Schedule" /> is built from systems whose declared order cannot be satisfied: a
///   system that names itself, a constraint that the order of the groups contradicts, or a cycle inside a group.
///   Nothing was prepared and no schedule was created.
/// </summary>
public sealed class ScheduleOrderException : InvalidOperationException {
  private ScheduleOrderException(string message, string group, string? otherGroup, Type[] systems)
    : base(message) {
    Group = group;
    OtherGroup = otherGroup;
    Systems = systems;
  }

  /// <summary>The group of the system whose constraint failed, or the group that has the cycle.</summary>
  public string Group { get; }

  /// <summary>
  ///   The group of the system a constraint names, when the order of the two groups contradicts the constraint;
  ///   null otherwise.
  /// </summary>
  public string? OtherGroup { get; }

  /// <summary>
  ///   The systems involved. For a cycle, its path: each system runs before the next, and the last is the first
  ///   again. For a constraint across groups, the system that declares it and then the one it names. For a
  ///   system that names itself, that system alone.
  /// </summary>
  public IReadOnlyList<Type> Systems { get; }

  internal static ScheduleOrderException Self(string group, Type system)
    => new($"System '{Names([system])[0]}' of group '{group}' declares that it runs before or after itself.",
      group, null, [system]);

  internal static ScheduleOrderException AcrossGroups(string group, Type system, bool before, string otherGroup,
    Type target) {
    var names = Names([system, target]);
    // The contradiction is that the other group is on the very side the system wants to be on.
    var side = before ? "before" : "after";
    return new ScheduleOrderException(
      $"System '{names[0]}' of group '{group}' declares that it runs {side} '{names[1]}', which is in group " +
      $"'{otherGroup}', but group '{otherGroup}' runs {side} group '{group}'. A constraint only orders the " +
      "systems of one group.", group, otherGroup, [system, target]);
  }

  internal static ScheduleOrderException Cycle(string group, Type[] path)
    => new(
      $"The systems of group '{group}' cannot be ordered, because their constraints form a cycle: " +
      $"{string.Join(" -> ", Names(path))}. Each system of the path declares that it runs before the next one, " +
      "or the next one that it runs after it.", group, null, path);

  // Simple names read best; the full name is only used for a type whose simple name another one shares.
  private static string[] Names(Type[] systems) {
    var names = new string[systems.Length];
    for (var index = 0; index < systems.Length; index++) {
      var system = systems[index];
      var ambiguous = Array.Exists(systems, other
        => other != system && string.Equals(other.Name, system.Name, StringComparison.Ordinal));
      names[index] = ambiguous ? system.FullName ?? system.Name : system.Name;
    }

    return names;
  }
}

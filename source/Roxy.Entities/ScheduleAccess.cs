// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;

namespace Roxy.Entities;

/// <summary>
///   Collects what one system type declares that it reads and writes. It is handed to
///   <see cref="ISchedulable{TSelf}.DeclareAccess" /> while a schedule with a concurrent group is built, and
///   decides which systems of the group may run at the same time. It has no use afterwards.
/// </summary>
public sealed class ScheduleAccess {
  private readonly Dictionary<Type, bool> _components = [];
  private readonly Dictionary<Type, bool> _resources = [];

  internal ScheduleAccess() {
  }

  /// <summary>Whether the system declared that it may touch anything, which conflicts with every other system.</summary>
  private bool IsUnknown { get; set; }

  /// <summary>Declares that the system reads component <typeparamref name="T" />.</summary>
  public ScheduleAccess Read<T>() where T : unmanaged, IComponent
    => Add(_components, typeof(T), false);

  /// <summary>Declares that the system writes component <typeparamref name="T" />, which includes reading it.</summary>
  public ScheduleAccess Write<T>() where T : unmanaged, IComponent
    => Add(_components, typeof(T), true);

  /// <summary>Declares that the system reads resource <typeparamref name="T" />.</summary>
  public ScheduleAccess ReadResource<T>() where T : unmanaged
    => Add(_resources, typeof(T), false);

  /// <summary>Declares that the system writes resource <typeparamref name="T" />, which includes reading it.</summary>
  [SuppressMessage("ReSharper", "UnusedMethodReturnValue.Global",
    Justification = "Every declaration returns the collector so a consumer can chain them; the API stays uniform.")]
  public ScheduleAccess WriteResource<T>() where T : unmanaged
    => Add(_resources, typeof(T), true);

  /// <summary>
  ///   Declares that the system may touch anything. It then runs on its own, as in a group that is not concurrent.
  ///   This is what a system that declares nothing gets.
  /// </summary>
  [SuppressMessage("ReSharper", "UnusedMethodReturnValue.Global",
    Justification = "Every declaration returns the collector so a consumer can chain them; the API stays uniform.")]
  public ScheduleAccess Unknown() {
    IsUnknown = true;
    return this;
  }

  /// <summary>
  ///   Whether two systems cannot run at the same time: either may touch anything, or they touch the same
  ///   component or resource and at least one of them writes it. A system compared with itself conflicts when it
  ///   writes anything.
  /// </summary>
  internal bool ConflictsWith(ScheduleAccess other)
    => IsUnknown || other.IsUnknown || Overlap(_components, other._components) ||
       Overlap(_resources, other._resources);

  private ScheduleAccess Add(Dictionary<Type, bool> declared, Type type, bool write) {
    declared[type] = write || declared.TryGetValue(type, out var written) && written;
    return this;
  }

  private static bool Overlap(Dictionary<Type, bool> left, Dictionary<Type, bool> right) {
    foreach (var (type, write) in left)
      if (right.TryGetValue(type, out var otherWrite) &&
          (write || otherWrite)) {
        return true;
      }

    return false;
  }
}

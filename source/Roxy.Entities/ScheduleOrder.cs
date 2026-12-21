// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities;

/// <summary>
///   Collects what one system type declares about where it runs in a group of a <see cref="Schedule" />. It is
///   handed to <see cref="ISchedulable{TSelf}.DeclareOrder" /> while a schedule is built and has no use afterwards.
///   A constraint only orders systems of the same group, and one that names a system the schedule does not
///   contain is ignored.
/// </summary>
public sealed class ScheduleOrder {
  internal ScheduleOrder() {
  }

  /// <summary>The systems the declaring one runs before.</summary>
  internal List<Type> Successors { get; } = [];

  /// <summary>The systems the declaring one runs after.</summary>
  internal List<Type> Predecessors { get; } = [];

  /// <summary>Declares that the system runs before <typeparamref name="TSystem" />.</summary>
  public ScheduleOrder Before<TSystem>() where TSystem : struct, ISystem {
    Successors.Add(typeof(TSystem));
    return this;
  }

  /// <summary>Declares that the system runs after <typeparamref name="TSystem" />.</summary>
  public ScheduleOrder After<TSystem>() where TSystem : struct, ISystem {
    Predecessors.Add(typeof(TSystem));
    return this;
  }
}

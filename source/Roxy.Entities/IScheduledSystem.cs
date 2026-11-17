// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities;

/// <summary>
///   A system prepared for one World, with its value already copied, as a <see cref="Schedule" /> runs it.
/// </summary>
public interface IScheduledSystem {
  /// <summary>
  ///   Runs the system once. <paramref name="commands" /> is the buffer of the group the system belongs to; the
  ///   schedule plays it back when the group ends, so the system only records into it.
  /// </summary>
  void Run(CommandBuffer commands);
}

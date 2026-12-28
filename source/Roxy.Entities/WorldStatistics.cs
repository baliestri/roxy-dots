// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.InteropServices;

namespace Roxy.Entities;

/// <summary>
///   Counts storage structures and native payload bytes, not managed object sizes. <see cref="GrowthEvents" /> counts
///   native payload growth only; query, command, and resource counters are separate init properties.
/// </summary>
[StructLayout(LayoutKind.Auto)]
public readonly record struct WorldStatistics(
  uint EntityCount,
  uint AllocatedSlots,
  int EntityPages,
  int ArchetypeCount,
  int ChunkCount,
  long ActivePayloadBytes,
  long RetainedPayloadBytes,
  long PeakPayloadBytes,
  long GrowthEvents
) {
  /// <summary>
  ///   Destroyed entities that still have cleanup components, which <see cref="EntityCount" /> leaves out. A number that
  ///   keeps growing means that something is never released.
  /// </summary>
  public uint AwaitingCleanupCount { get; init; }

  /// <summary>Prepared queries published in this World.</summary>
  public int QueryPlanCount { get; init; }

  /// <summary>Published query-to-archetype bindings, including bindings to archetypes without chunks.</summary>
  public int QueryBindingCount { get; init; }

  /// <summary>Capacity growth of query metadata; growth reserved by a failed preparation stays counted.</summary>
  public long QueryGrowthEvents { get; init; }

  /// <summary>Commands recorded by every buffer of this World; cumulative and saturating.</summary>
  public long CommandsRecorded { get; init; }

  /// <summary>Recorded commands applied by playback; a failed command is never counted. Cumulative and saturating.</summary>
  public long CommandsExecuted { get; init; }

  /// <summary>Resources this World currently holds, one per type.</summary>
  public int ResourceCount { get; init; }

  /// <summary>
  ///   Bytes of the resource values, in native memory of their own. They are not part of the chunk payload
  ///   counters.
  /// </summary>
  public long ResourceBytes { get; init; }

  /// <summary>Buffers whose elements outgrew their chunk, each in a block of native memory of its own.</summary>
  public int BufferBlockCount { get; init; }

  /// <summary>
  ///   Bytes of those blocks, the room not used included. They are not part of the chunk payload counters.
  /// </summary>
  public long BufferBytes { get; init; }
}

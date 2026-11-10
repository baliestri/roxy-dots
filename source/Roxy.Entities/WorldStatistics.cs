// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under zlib license.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.InteropServices;

namespace Roxy.Entities;

/// <summary>Counts storage structures and native payload bytes, not managed object sizes.</summary>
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
);

// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.InteropServices;

namespace Roxy.Entities;

/// <summary>
///   A by-value snapshot of a command buffer. Count and PayloadBytes are logical lengths; capacities never shrink.
///   GrowthEvents, TotalRecorded and TotalApplied are cumulative for the instance and survive Reset.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct CommandBufferStatistics(
  int Count,
  int CommandCapacity,
  int PayloadBytes,
  int PayloadCapacity,
  long GrowthEvents,
  long TotalRecorded,
  long TotalApplied
);

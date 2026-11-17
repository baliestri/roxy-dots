// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.InteropServices;

namespace Roxy.Entities.Commands;

/// <summary>
///   What a command buffer recorded between two positions: a run of records, the payload bytes they own, and the
///   creations among them. Nothing else in the buffer is needed to replay it.
/// </summary>
/// <param name="Records">The index of the first record.</param>
/// <param name="RecordCount">The number of records.</param>
/// <param name="Payload">The offset of the first payload byte.</param>
/// <param name="PayloadBytes">The number of payload bytes.</param>
/// <param name="Created">The number of creations recorded before the run.</param>
/// <param name="CreatedCount">The number of creations in the run.</param>
[StructLayout(LayoutKind.Auto)]
internal readonly record struct CommandSegment(
  int Records,
  int RecordCount,
  int Payload,
  int PayloadBytes,
  int Created,
  int CreatedCount
);

// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.InteropServices;
using Roxy.Entities.Registration;

namespace Roxy.Entities.Commands;

/// <summary>
///   A recorded structural operation. Destroy and Create use the default component; operations without a value
///   have a zero payload length.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal readonly record struct CommandRecord(
  CommandKind Kind,
  Entity Entity,
  ComponentTypeId Component,
  int PayloadOffset,
  int PayloadLength
) {
  /// <summary>
  ///   Zero when the record targets <see cref="Entity" />. Otherwise the one-based position of a creation of the
  ///   same recording: the one a Create or Clone record fills, or the one another
  ///   record targets.
  /// </summary>
  internal int Deferred { get; init; }

  /// <summary>
  ///   What to add to the position in the references of the payload to find the creation they stand for. They are written
  ///   once, by the buffer that recorded them, and only this changes when the record is appended to another one.
  /// </summary>
  internal int ReferenceShift { get; init; }

  /// <summary>What the command does.</summary>
  // Declared here to be stored next to HoldsReferences, so the record has no empty bytes in the middle and stays small.
  internal CommandKind Kind { get; } = Kind;

  /// <summary>
  ///   Whether the payload holds handles that <see cref="CommandBuffer.Reference" /> gave out, which playback replaces. In
  ///   a clone, <see cref="Entity" /> is one.
  /// </summary>
  internal bool HoldsReferences { get; init; }
}

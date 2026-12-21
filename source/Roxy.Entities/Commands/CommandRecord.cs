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
  ///   same recording: the one a Create record fills, or the one another record targets.
  /// </summary>
  internal int Deferred { get; init; }
}

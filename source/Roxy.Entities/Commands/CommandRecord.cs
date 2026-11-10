// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under zlib license.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.InteropServices;
using Roxy.Entities.Registration;

namespace Roxy.Entities.Commands;

/// <summary>
///   A recorded structural operation. Destroy uses the default component; operations without a value have a zero
///   payload length.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal readonly record struct CommandRecord(
  CommandKind Kind,
  Entity Entity,
  ComponentTypeId Component,
  int PayloadOffset,
  int PayloadLength
);

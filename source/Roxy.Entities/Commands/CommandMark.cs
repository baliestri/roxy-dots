// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.InteropServices;

namespace Roxy.Entities.Commands;

/// <summary>A position in the recording of a command buffer: how much it holds of each thing it records.</summary>
/// <param name="Records">The number of records.</param>
/// <param name="Payload">The number of payload bytes.</param>
/// <param name="Created">The number of creations.</param>
[StructLayout(LayoutKind.Auto)]
internal readonly record struct CommandMark(int Records, int Payload, int Created);

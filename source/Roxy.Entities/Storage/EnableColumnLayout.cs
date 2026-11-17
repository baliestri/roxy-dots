// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.InteropServices;
using Roxy.Entities.Registration;

namespace Roxy.Entities.Storage;

/// <summary>
///   The bit column of an enableable type in a chunk payload: one bit per row, set while the component is enabled.
/// </summary>
/// <param name="Id">The enableable component.</param>
/// <param name="Offset">Where the bits start in the payload.</param>
/// <param name="VersionIndex">
///   Where a chunk keeps the change version of the component: the slot of its data column, or a slot of its own
///   for a tag.
/// </param>
[StructLayout(LayoutKind.Sequential)]
internal readonly record struct EnableColumnLayout(ComponentTypeId Id, int Offset, int VersionIndex);

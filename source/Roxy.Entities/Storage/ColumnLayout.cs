// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under zlib license.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.InteropServices;
using Roxy.Entities.Registration;

namespace Roxy.Entities.Storage;

[StructLayout(LayoutKind.Sequential)]
internal readonly record struct ColumnLayout(ComponentTypeId Id, int Offset, int ElementSize) {
  /// <summary>The position of the column in its layout, which is also where a chunk keeps its change version.</summary>
  internal int Index { get; init; }
}

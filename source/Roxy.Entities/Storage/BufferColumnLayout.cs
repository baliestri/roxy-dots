// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.InteropServices;
using Roxy.Entities.Registration;

namespace Roxy.Entities.Storage;

/// <summary>A data column whose rows are buffers, with what it takes to free and to check them.</summary>
[StructLayout(LayoutKind.Auto)]
internal readonly record struct BufferColumnLayout(
  ComponentTypeId Id,
  int Offset,
  int RowSize,
  int ElementSize,
  int InlineCapacity);

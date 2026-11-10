// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under zlib license.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.InteropServices;

namespace Roxy.Entities.Storage;

[StructLayout(LayoutKind.Sequential)]
internal readonly record struct CopyOperation(int SourceOffset, int DestinationOffset, int Size);

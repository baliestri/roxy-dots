// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.InteropServices;

namespace Roxy.Entities.Access;

[StructLayout(LayoutKind.Sequential)]
internal readonly record struct AccessToken(int Slot, ulong Generation);

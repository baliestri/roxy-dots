// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.InteropServices;

namespace Roxy.Entities.Access;

[StructLayout(LayoutKind.Sequential)]
// Kept at sixteen bytes: a token is copied into every scope, enumerator and chunk, and validated on every
// access. The change version of the acquisition lives with its lease, not here.
internal readonly record struct AccessToken(int Slot, ulong Generation);

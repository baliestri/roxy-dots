// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under zlib license.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.InteropServices;
using Roxy.Entities.Registration;

namespace Roxy.Entities.Queries;

[StructLayout(LayoutKind.Sequential)]
internal readonly record struct QueryAccessEntry(ComponentTypeId Id, QueryAccessMode Mode);

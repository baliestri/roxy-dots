// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Runtime.InteropServices;
using Roxy.Entities.Registration;

namespace Roxy.Entities.Storage;

/// <summary>
///   One component of a set that entities are created with. The value is null for a tag and for data that starts as
///   zero bytes, and for a buffer it is the elements, or null when there are none.
/// </summary>
[StructLayout(LayoutKind.Auto)]
internal readonly record struct TemplateComponent(RegisteredComponent Component, byte[]? Value, bool Enabled);

// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.Registration;

/// <summary>A registry-local identifier. Zero is invalid.</summary>
internal readonly record struct ComponentTypeId(int Value);

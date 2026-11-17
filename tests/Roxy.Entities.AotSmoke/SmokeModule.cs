// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.AotSmoke;

/// <summary>The module of the smoke assembly; its registration is generated at build time.</summary>
[Module]
[Registers<SmokeComponents.Value<int>>]
internal partial struct SmokeModule;

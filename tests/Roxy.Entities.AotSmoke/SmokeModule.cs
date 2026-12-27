// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.AotSmoke;

/// <summary>The module of the smoke assembly; its registration is generated at build time.</summary>
[Module]
[Registers<SmokeComponents.Value<int>>]
[Registers<SmokeComponents.Value<Entity>>]
[RegistersResource<SmokeComponents.Squad>("squad")]
[RegistersResource<MigrationSmoke.Leader>("Leader")]
[DropsComponent("Mana")]
[DropsResource("Weather")]
internal partial struct SmokeModule;

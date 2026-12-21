// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.CodeAnalysis.Tests.Fixtures;

/// <summary>The single module of the test assembly; its registration is generated.</summary>
[Module]
[Registers<Value<int>>]
internal partial struct TestModule;

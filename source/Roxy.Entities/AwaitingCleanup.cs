// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities;

/// <summary>
///   Marks an entity that was destroyed and still has cleanup components. Use it in the filters of queries and systems.
///   Every runtime registers it, and only the runtime adds and removes it.
/// </summary>
[Tag]
public readonly struct AwaitingCleanup : IComponent;

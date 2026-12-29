// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities;

/// <summary>
///   A component, tag, or buffer element that survives the destruction of its entity, to say what has to be released
///   outside the World. Destroying the entity removes everything else and adds <see cref="AwaitingCleanup" />; removing
///   the last cleanup component then frees the entity. It cannot be disabled.
/// </summary>
public interface ICleanupComponent : IComponent;

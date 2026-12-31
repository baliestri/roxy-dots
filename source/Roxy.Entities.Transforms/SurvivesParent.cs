// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.Transforms;

/// <summary>
///   Keeps the entity when its parent is destroyed. Instead of being destroyed too, it is detached and stays where it was,
///   with its own children.
/// </summary>
[Tag]
public readonly struct SurvivesParent : IComponent;

// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities;

/// <summary>
///   A component or tag that can be disabled and enabled per entity without a structural change. A disabled
///   component keeps its data and stays on the entity.
/// </summary>
public interface IEnableableComponent : IComponent;

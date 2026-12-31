// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities;

/// <summary>
///   A component or buffer element whose handles name entities that belong to the one that has it, such as the wheels of
///   a car. <see cref="World.Clone" /> clones them too, and the ones that their own links name. Nothing else follows a
///   link: destroying an entity leaves the ones it names alone.
/// </summary>
/// <remarks>
///   The mapper of the type finds the handles, the same one that snapshots use. Modules generate it. For a type registered
///   by hand, <see cref="RuntimeBuilder.MapEntityReferences{T}" /> adds it; <see cref="RuntimeBuilder.Build" /> fails
///   without one.
/// </remarks>
public interface ILinkComponent : IComponent;

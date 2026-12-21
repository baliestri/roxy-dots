// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities;

/// <summary>
///   A statically known set of registrations, chosen explicitly by the application through
///   <see cref="RuntimeBuilder.AddModule{TModule}" />. Implementations are normally generated for a type marked
///   with <see cref="ModuleAttribute" />.
/// </summary>
public interface IModule {
  /// <summary>Registers the module's concrete component and tag types.</summary>
  abstract static void Register(RuntimeBuilder builder);
}

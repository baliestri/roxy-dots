// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;

namespace Roxy.Entities.Serialization;

/// <summary>
///   Describes the bytes of an older version of a component or resource, and how they become
///   <typeparamref name="TCurrent" /> when an older snapshot is restored. The type keeps the fields the old version had,
///   in the same order; its own name does not matter.
/// </summary>
[SuppressMessage("ReSharper", "TypeParameterCanBeVariant",
  Justification = "Variance never applies to a type argument that is a value type.")]
public interface IMigratesTo<TCurrent> where TCurrent : unmanaged {
  /// <summary>
  ///   Returns the current value for this old one. It runs once for each restored value. An <see cref="Entity" /> can be
  ///   copied as it is: it still names the World that was saved, and is mapped afterwards with the current type.
  /// </summary>
  TCurrent Migrate();
}

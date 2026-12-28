// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;

namespace Roxy.Entities;

/// <summary>
///   Tells the module of the assembly that older snapshots saved this layout as <paramref name="displayName" />. On a
///   component, tag, or resource, it is a type that was renamed or moved. On a struct that implements
///   <see cref="Serialization.IMigratesTo{TCurrent}" />, it is an old version whose values are converted.
/// </summary>
// ReSharper disable RedundantAttributeUsageProperty
[AttributeUsage(AttributeTargets.Struct, AllowMultiple = true, Inherited = false)]
// ReSharper restore RedundantAttributeUsageProperty
public sealed class FormerNameAttribute(string displayName) : Attribute {
  /// <summary>The display name in those snapshots: for a component, the full name its type had then.</summary>
  [SuppressMessage("ReSharper", "UnusedMember.Global",
    Justification = "Exposes the constructor argument, as attributes should; the generator reads it statically.")]
  public string DisplayName { get; } = displayName;

  /// <summary>
  ///   Whether a snapshot without layout hashes holds this old version when its size fits more than one. It is only for
  ///   a struct that implements <see cref="Serialization.IMigratesTo{TCurrent}" />.
  /// </summary>
  [SuppressMessage("ReSharper", "UnusedMember.Global",
    Justification = "Applications set it in the attribute; the generator reads it statically.")]
  public bool WithoutHash { get; init; }
}

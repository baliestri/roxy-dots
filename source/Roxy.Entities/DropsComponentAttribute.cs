// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Diagnostics.CodeAnalysis;

namespace Roxy.Entities;

/// <summary>
///   Tells a module to skip the components and tags that older snapshots saved as <paramref name="displayName" />, which
///   no longer exist. Their entities are restored without them.
/// </summary>
// ReSharper disable RedundantAttributeUsageProperty
[AttributeUsage(AttributeTargets.Struct, AllowMultiple = true, Inherited = false)]
// ReSharper restore RedundantAttributeUsageProperty
public sealed class DropsComponentAttribute(string displayName) : Attribute {
  /// <summary>The display name in those snapshots, which no current component can have.</summary>
  [SuppressMessage("ReSharper", "UnusedMember.Global",
    Justification = "Exposes the constructor argument, as attributes should; the generator reads it statically.")]
  public string DisplayName { get; } = displayName;
}

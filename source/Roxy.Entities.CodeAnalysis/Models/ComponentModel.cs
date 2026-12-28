// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.CodeAnalysis.Models;

/// <summary>A registrable concrete component or tag. Names are already formatted for emission.</summary>
/// <param name="TypeName">Fully qualified C# name, including <c>global::</c>.</param>
/// <param name="DisplayName">Qualified name without <c>global::</c>, used as the registry display name.</param>
/// <param name="IsTag">True for presence-only tags.</param>
/// <param name="LayoutHash">The hash of the type's fields that snapshots compare; zero for a tag.</param>
internal sealed record ComponentModel(string TypeName, string DisplayName, bool IsTag, ulong LayoutHash) {
  /// <summary>True for the element of a buffer.</summary>
  internal bool IsBuffer { get; init; }

  /// <summary>The capacity the attribute of a buffer element gives, or null when it leaves it to the runtime.</summary>
  internal int? InlineCapacity { get; init; }

  /// <summary>What maps the entity handles inside the component; only the generator asks for it.</summary>
  internal ReferenceModel References { get; init; } = ReferenceModel.None;
}

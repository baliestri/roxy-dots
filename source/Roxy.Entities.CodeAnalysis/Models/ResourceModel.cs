// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.CodeAnalysis.Models;

/// <summary>A resource listed on a module.</summary>
/// <param name="TypeName">Fully qualified C# name, including <c>global::</c>.</param>
/// <param name="DisplayName">The name given in the attribute, formatted as a C# literal.</param>
/// <param name="LayoutHash">The hash of the type's fields that snapshots compare.</param>
/// <param name="References">What maps the entity handles inside the resource.</param>
internal sealed record ResourceModel(string TypeName, string DisplayName, ulong LayoutHash, ReferenceModel References);

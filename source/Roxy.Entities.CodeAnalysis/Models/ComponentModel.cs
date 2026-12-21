// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.CodeAnalysis.Models;

/// <summary>A registrable concrete component or tag. Names are already formatted for emission.</summary>
/// <param name="TypeName">Fully qualified C# name, including <c>global::</c>.</param>
/// <param name="DisplayName">Qualified name without <c>global::</c>, used as the registry display name.</param>
/// <param name="IsTag">True for presence-only tags.</param>
internal sealed record ComponentModel(string TypeName, string DisplayName, bool IsTag);

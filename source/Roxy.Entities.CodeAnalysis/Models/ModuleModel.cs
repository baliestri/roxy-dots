// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.CodeAnalysis.Models;

/// <summary>The declared module of an assembly and the types it lists explicitly.</summary>
/// <param name="Namespace">Containing namespace, or an empty string for the global namespace.</param>
/// <param name="Keyword">Keywords that declare the type: <c>struct</c> or <c>record struct</c>.</param>
/// <param name="Name">Simple type name.</param>
/// <param name="HintName">Stable prefix for the generated file name.</param>
/// <param name="Listed">Types listed with the registers attribute.</param>
/// <param name="Resources">Resources listed with the registers resource attribute.</param>
/// <param name="FormerNames">What the module and the types it lists declare about older snapshots.</param>
internal sealed record ModuleModel(
  string Namespace,
  string Keyword,
  string Name,
  string HintName,
  EquatableArray<ComponentModel> Listed,
  EquatableArray<ResourceModel> Resources,
  EquatableArray<FormerNameModel> FormerNames
);

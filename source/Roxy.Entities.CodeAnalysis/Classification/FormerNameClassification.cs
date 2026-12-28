// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Collections.Immutable;
using Roxy.Entities.CodeAnalysis.Models;

namespace Roxy.Entities.CodeAnalysis.Classification;

/// <summary>What a type declares about older snapshots.</summary>
/// <param name="Calls">The calls the module makes for it.</param>
/// <param name="Violation">Why its former names cannot be used, or null.</param>
/// <param name="IsUnnamed">True for an old version that does not say which name it had.</param>
internal sealed record FormerNameClassification(
  ImmutableArray<FormerNameModel> Calls,
  Violation? Violation,
  bool IsUnnamed
);

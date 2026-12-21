// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Collections.Immutable;
using Roxy.Entities.CodeAnalysis.Models;

namespace Roxy.Entities.CodeAnalysis.Classification;

/// <summary>The outcome of classifying one type against the component contract.</summary>
/// <param name="Model">The registrable model, or null when the type is not a valid, accessible component.</param>
/// <param name="Violations">Contract errors found on the declaration.</param>
/// <param name="IsInaccessible">True for an otherwise valid component that generated code cannot name.</param>
internal sealed record ComponentClassification(
  ComponentModel? Model,
  ImmutableArray<Violation> Violations,
  bool IsInaccessible
);

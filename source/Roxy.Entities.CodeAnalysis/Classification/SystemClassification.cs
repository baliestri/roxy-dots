// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under zlib license.
// See the LICENSE file in the repository root for full license text.

using System.Collections.Immutable;
using Roxy.Entities.CodeAnalysis.Models;

namespace Roxy.Entities.CodeAnalysis.Classification;

/// <summary>The outcome of classifying one type against the system contract.</summary>
/// <param name="Model">The system model, or null when no runner can be generated.</param>
/// <param name="Violations">Contract errors found on the declaration.</param>
internal sealed record SystemClassification(SystemModel? Model, ImmutableArray<Violation> Violations);

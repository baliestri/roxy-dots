// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Collections.Immutable;
using Roxy.Entities.CodeAnalysis.Models;

namespace Roxy.Entities.CodeAnalysis.Classification;

/// <summary>The outcome of classifying one type against the module contract.</summary>
/// <param name="Model">The module model, or null when the type is not a valid module.</param>
/// <param name="Violations">Contract errors found on the declaration.</param>
internal sealed record ModuleClassification(ModuleModel? Model, ImmutableArray<Violation> Violations);

// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Microsoft.CodeAnalysis;

namespace Roxy.Entities.CodeAnalysis.Models;

/// <summary>
///   A contract violation found by classification. It holds a location, so it is consumed by analyzers only and is
///   never stored in a generator model.
/// </summary>
internal sealed record Violation(string Id, Location Location, string Subject);

// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.CodeAnalysis.Models;

/// <summary>The generated code that maps every entity handle a type holds; empty when it holds none.</summary>
/// <param name="Accessors">Declarations that reach fields generated code cannot name, already formatted.</param>
/// <param name="Statements">The body of the mapper, one formatted line per item.</param>
internal sealed record ReferenceModel(EquatableArray<string> Accessors, EquatableArray<string> Statements) {
  internal static ReferenceModel None { get; } = new(default, default);
}

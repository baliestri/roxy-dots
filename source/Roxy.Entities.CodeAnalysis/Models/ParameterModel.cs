// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.CodeAnalysis.Models;

/// <summary>One <c>Execute</c> parameter, in declaration order.</summary>
/// <param name="Kind">How the runner supplies the argument.</param>
/// <param name="TypeName">Fully qualified C# type name, including <c>global::</c>.</param>
/// <param name="Name">The declared parameter name.</param>
internal sealed record ParameterModel(ParameterKind Kind, string TypeName, string Name) {
  /// <summary>True for a column or optional component whose type can be disabled per entity.</summary>
  public bool Enableable { get; init; }
}

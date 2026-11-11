// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under zlib license.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.CodeAnalysis.Models;

/// <summary>A valid system declaration. Every name is already formatted for emission.</summary>
/// <param name="Namespace">Containing namespace, or an empty string for the global namespace.</param>
/// <param name="Containers">Declarations of the containing types, outermost first, such as <c>partial class X</c>.</param>
/// <param name="Name">Simple type name.</param>
/// <param name="HintName">Stable prefix for the generated file name.</param>
/// <param name="Parameters">The <c>Execute</c> parameters in declaration order.</param>
/// <param name="All">Fully qualified types required by filters.</param>
/// <param name="Any">Fully qualified types of the Any group.</param>
/// <param name="None">Fully qualified types excluded by filters.</param>
internal sealed record SystemModel(
  string Namespace,
  EquatableArray<string> Containers,
  string Name,
  string HintName,
  EquatableArray<ParameterModel> Parameters,
  EquatableArray<string> All,
  EquatableArray<string> Any,
  EquatableArray<string> None
) {
  /// <summary>Fully qualified types whose change the system waits for; each is also required.</summary>
  public EquatableArray<string> Changed { get; init; }
}

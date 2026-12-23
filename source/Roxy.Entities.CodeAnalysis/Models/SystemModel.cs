// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.CodeAnalysis.Models;

/// <summary>A valid system declaration. Every name is already formatted for emission.</summary>
/// <param name="Namespace">Containing namespace, or an empty string for the global namespace.</param>
/// <param name="Containers">Declarations of the containing types, outermost first, such as <c>partial class X</c>.</param>
/// <param name="Keyword">Keywords that declare the type: <c>struct</c> or <c>record struct</c>.</param>
/// <param name="Name">Simple type name.</param>
/// <param name="HintName">Stable prefix for the generated file name.</param>
/// <param name="Parameters">The <c>Execute</c> parameters in declaration order.</param>
/// <param name="All">Fully qualified types required by filters.</param>
/// <param name="Any">Fully qualified types of the Any group.</param>
/// <param name="None">Fully qualified types excluded by filters.</param>
internal sealed record SystemModel(
  string Namespace,
  EquatableArray<string> Containers,
  string Keyword,
  string Name,
  string HintName,
  EquatableArray<ParameterModel> Parameters,
  EquatableArray<string> All,
  EquatableArray<string> Any,
  EquatableArray<string> None
) {
  /// <summary>Fully qualified types whose change the system waits for; each is also required.</summary>
  public EquatableArray<string> Changed { get; init; }

  /// <summary>
  ///   True when a column or a filter of the system uses a type that can be disabled per entity, so the runner
  ///   has to ask for every row whether it is selected.
  /// </summary>
  public bool RowFilter { get; init; }

  /// <summary>Fully qualified systems this one declares that it runs before, sorted and without repetition.</summary>
  public EquatableArray<string> RunBefore { get; init; }

  /// <summary>Fully qualified systems this one declares that it runs after, sorted and without repetition.</summary>
  public EquatableArray<string> RunAfter { get; init; }

  /// <summary>True when the system declares that its chunks may run at the same time on several threads.</summary>
  public bool Parallel { get; init; }
}

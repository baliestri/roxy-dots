// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.Storage;

internal sealed class TransitionPlan {
  private readonly CopyOperation[] _copies;
  private readonly (EnableColumnLayout Source, EnableColumnLayout Destination)[] _enableCopies = [];
  private readonly EnableColumnLayout[] _enableDefaults = [];

  internal TransitionPlan(Archetype destination, ReadOnlySpan<CopyOperation> copies) {
    Destination = destination;
    _copies = copies.ToArray();
  }

  internal Archetype Destination { get; }
  internal ReadOnlySpan<CopyOperation> Copies => _copies;

  /// <summary>The bit columns both archetypes have: the state of the entity moves with it.</summary>
  internal ReadOnlySpan<(EnableColumnLayout Source, EnableColumnLayout Destination)> EnableCopies {
    get => _enableCopies;
    init => _enableCopies = value.ToArray();
  }

  /// <summary>The bit columns only the destination has: a component that was just added starts enabled.</summary>
  internal ReadOnlySpan<EnableColumnLayout> EnableDefaults {
    get => _enableDefaults;
    init => _enableDefaults = value.ToArray();
  }
}
